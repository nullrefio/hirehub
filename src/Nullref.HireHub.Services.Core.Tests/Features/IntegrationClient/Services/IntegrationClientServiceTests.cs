using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.ApiToken.Models;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Models;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.IntegrationClient.Services;

/// <summary>Chunk 46b - staff admin CRUD for integration clients. Clients live in the tenant schema, their tokens in
/// the Admin database; "another tenant" is a second tenant database behind a second service instance.</summary>
public class IntegrationClientServiceTests : TestBase
{
    private readonly IntegrationClientCache _cache = new();

    private IntegrationClientService BuildService() => GetService<IntegrationClientService>(OpenAdminContext(), _cache);

    private static CreateIntegrationClientModel NewModel(string slug = "northwind-therapy", string name = "Northwind Therapy Partners") => new()
    {
        Name = name,
        Slug = slug,
        SourceLabel = "Northwind Therapy",
    };

    private Guid DefaultPipelineId()
    {
        using var context = OpenTenantContext();
        return context.Pipeline.Single(x => x.IsDefault).Id;
    }

    private TenantEntity.IntegrationClient Row(Guid id)
    {
        using var context = OpenTenantContext();
        return context.IntegrationClient.AsNoTracking().Single(x => x.Id == id);
    }

    private async Task<Guid> AddToken(Guid tenantId, Guid? clientId, string name, DateTime? lastUsedAt = null, DateTime? expiresAt = null)
    {
        using var admin = OpenAdminContext();
        var row = new AdminEntity.ApiToken
        {
            TenantId = tenantId,
            Name = name,
            TokenHash = ApiTokenHasher.Hash(name + Guid.NewGuid()),
            IntegrationClientId = clientId,
            LastUsedAt = lastUsedAt,
            ExpiresAt = expiresAt,
        };
        admin.ApiToken.Add(row);
        await admin.SaveChangesAsync();
        return row.Id;
    }

    // ---------- M20: user role mapping ----------

    [Fact]
    public async Task Create_WithUserSettings_StoresThemAndReturnsRoleNames()
    {
        var model = NewModel();
        model.CanManageUsers = true;
        model.LinkExistingUsers = true;
        model.SendUserInvites = false;
        model.DefaultUserRoleId = RecruiterRoleId;
        model.UserRoleMapping = [new IntegrationClientUserRoleModel { ExternalRole = "Recruiter", RoleId = RecruiterRoleId }];

        var created = await BuildService().Create(model);

        Assert.True(created.CanManageUsers);
        Assert.True(created.LinkExistingUsers);
        Assert.False(created.SendUserInvites);
        Assert.Equal("Recruiter", created.DefaultUserRoleName);
        Assert.Equal("Recruiter", Assert.Single(created.UserRoleMapping).RoleName);
        Assert.Equal(RecruiterRoleId, Row(created.Id).UserRoleMapping.Single().RoleId);
    }

    [Fact]
    public async Task Create_WithoutUserSettings_KeepsTheSafeDefaults()
    {
        var created = await BuildService().Create(NewModel());

        Assert.False(created.CanManageUsers);
        Assert.False(created.LinkExistingUsers);
        Assert.True(created.SendUserInvites);
        Assert.Empty(created.UserRoleMapping);
    }

    [Fact]
    public async Task Create_MappingAnAdministrativeRole_IsRefused_AndNothingIsSaved()
    {
        var model = NewModel();
        model.UserRoleMapping = [new IntegrationClientUserRoleModel { ExternalRole = "boss", RoleId = AdminRoleId }];
        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildService().Create(model));
        Assert.Equal("role_not_allowed_for_integration", ex.Code);

        var asDefault = NewModel("other");
        asDefault.DefaultUserRoleId = AdminRoleId;
        await Assert.ThrowsAsync<CodedUnprocessableException>(() => BuildService().Create(asDefault));

        using var context = OpenTenantContext();
        Assert.Empty(context.IntegrationClient);
    }

    [Fact]
    public async Task Update_OmittedUserSettings_AreUnchanged_AndAMissingRoleIsRefused()
    {
        var model = NewModel();
        model.CanManageUsers = true;
        model.UserRoleMapping = [new IntegrationClientUserRoleModel { ExternalRole = "Recruiter", RoleId = RecruiterRoleId }];
        var created = await BuildService().Create(model);

        var updated = await BuildService().Update(created.Id, new UpdateIntegrationClientModel { Name = "Renamed", SourceLabel = "Northwind Therapy" });

        Assert.True(updated.CanManageUsers);
        Assert.Single(updated.UserRoleMapping);

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().Update(created.Id, new UpdateIntegrationClientModel
        {
            Name = "Renamed", SourceLabel = "Northwind Therapy",
            UserRoleMapping = [new IntegrationClientUserRoleModel { ExternalRole = "ghost", RoleId = Guid.NewGuid() }],
        }));
    }

    // ---------- create ----------

    [Fact]
    public async Task Create_StoresTheClient_TrimmedAndActive_AndReturnsTheModel()
    {
        var created = await BuildService().Create(new CreateIntegrationClientModel
        {
            Name = "  Northwind Therapy Partners ",
            Slug = " northwind-therapy ",
            SourceLabel = "  Northwind Therapy ",
            Description = "  A job board  ",
        });

        Assert.Equal("Northwind Therapy Partners", created.Name);
        Assert.Equal("northwind-therapy", created.Slug);
        Assert.Equal("Northwind Therapy", created.SourceLabel);
        Assert.Equal("A job board", created.Description);
        Assert.True(created.IsActive);
        Assert.Empty(created.Tokens);
        Assert.Null(created.LastSeenAt);
        Assert.InRange((DateTime.UtcNow - created.CreatedAt).TotalMinutes, -1, 1);
        var row = Row(created.Id);
        Assert.Equal("northwind-therapy", row.Slug);
        Assert.True(row.IsActive);
    }

    [Fact]
    public async Task Create_BlankDescription_BecomesNull()
    {
        var model = NewModel();
        model.Description = "   ";

        Assert.Null((await BuildService().Create(model)).Description);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("board9")]
    [InlineData("northwind-therapy")]
    [InlineData("a-b-c-1-2")]
    public async Task Create_ValidSlugs_AreAccepted(string slug)
        => Assert.Equal(slug, (await BuildService().Create(NewModel(slug))).Slug);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Northwind")]
    [InlineData("northwind therapy")]
    [InlineData("northwind_therapy")]
    [InlineData("-northwind")]
    [InlineData("northwind-")]
    [InlineData("northwind--therapy")]
    [InlineData("jacksön")]
    [InlineData("northwind.therapy")]
    public async Task Create_InvalidSlugs_AreRejectedWithAFieldError(string slug)
    {
        var ex = await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().Create(NewModel(slug)));

        Assert.Contains(nameof(CreateIntegrationClientModel.Slug), ex.Errors.Keys);
        Assert.Empty(OpenTenantContext().IntegrationClient);
    }

    [Fact]
    public async Task Create_SlugOfExactlyFiftyCharacters_IsAccepted_AndFiftyOneIsRejected()
    {
        var fifty = new string('a', 50);
        Assert.Equal(fifty, (await BuildService().Create(NewModel(fifty))).Slug);

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().Create(NewModel(new string('b', 51))));
    }

    [Theory]
    [InlineData("", "Label", "Name")]
    [InlineData("   ", "Label", "Name")]
    [InlineData("Name", "", "SourceLabel")]
    [InlineData("Name", "  ", "SourceLabel")]
    public async Task Create_MissingNameOrSourceLabel_IsRejected(string name, string label, string field)
    {
        var ex = await Assert.ThrowsAsync<RequestValidationException>(() =>
            BuildService().Create(new CreateIntegrationClientModel { Name = name, SourceLabel = label, Slug = "x" }));

        Assert.Contains(field, ex.Errors.Keys);
    }

    [Fact]
    public async Task Create_LengthLimits_MatchTheEntity_MeasuredOnTheTrimmedText()
    {
        var model = NewModel();
        model.Name = "  " + new string('n', 150) + "  ";
        model.SourceLabel = new string('s', 100);
        model.Description = new string('d', 500);
        Assert.Equal(150, (await BuildService().Create(model)).Name.Length);

        foreach (var (mutate, field) in new (Action<CreateIntegrationClientModel>, string)[]
        {
            (m => m.Name = new string('n', 151), "Name"),
            (m => m.SourceLabel = new string('s', 101), "SourceLabel"),
            (m => m.Description = new string('d', 501), "Description"),
        })
        {
            var bad = NewModel("other-slug");
            mutate(bad);
            var ex = await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().Create(bad));
            Assert.Contains(field, ex.Errors.Keys);
        }
    }

    [Fact]
    public async Task Create_DuplicateSlug_IsAConflict_Code_slug_taken()
    {
        await BuildService().Create(NewModel("dup"));

        var ex = await Assert.ThrowsAsync<ConflictException>(() => BuildService().Create(NewModel("dup", "Another name")));

        Assert.Equal("slug_taken", ex.Code);
        Assert.Single(OpenTenantContext().IntegrationClient);
    }

    [Fact]
    public async Task Create_DuplicateSlug_IsStillAConflict_WhenTheExistingClientIsInactive()
    {
        var first = await BuildService().Create(NewModel("dup"));
        await BuildService().Deactivate(first.Id);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => BuildService().Create(NewModel("dup")));

        Assert.Equal("slug_taken", ex.Code);
    }

    [Fact]
    public async Task Create_UnknownPipeline_IsRejected()
    {
        var model = NewModel();
        model.DefaultPipelineId = Guid.NewGuid();

        var ex = await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().Create(model));

        Assert.Contains(nameof(CreateIntegrationClientModel.DefaultPipelineId), ex.Errors.Keys);
        Assert.Empty(OpenTenantContext().IntegrationClient);
    }

    [Fact]
    public async Task Create_EmptyGuidPipelineOrRecruiter_IsRejected()
    {
        var pipeline = NewModel();
        pipeline.DefaultPipelineId = Guid.Empty;
        var recruiter = NewModel("other");
        recruiter.DefaultRecruiterUserId = Guid.Empty;

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().Create(pipeline));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().Create(recruiter));
    }

    [Fact]
    public async Task Create_UnknownRecruiter_IsRejected()
    {
        var model = NewModel();
        model.DefaultRecruiterUserId = Guid.NewGuid();

        var ex = await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().Create(model));

        Assert.Contains(nameof(CreateIntegrationClientModel.DefaultRecruiterUserId), ex.Errors.Keys);
    }

    [Fact]
    public async Task Create_InactiveRecruiter_IsRejected()
    {
        var userId = SignInAsAdmin();
        using (var context = OpenTenantContext())
        {
            context.UserAccount.Single(x => x.UserId == userId).IsActive = false;
            context.SaveChanges();
        }
        var model = NewModel();
        model.DefaultRecruiterUserId = userId;

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().Create(model));
    }

    [Fact]
    public async Task Create_WithExistingPipelineAndRecruiter_StoresThem_AndTheModelResolvesTheirNames()
    {
        var recruiter = SignInAsAdmin();
        var pipelineId = DefaultPipelineId();
        var model = NewModel();
        model.DefaultPipelineId = pipelineId;
        model.DefaultRecruiterUserId = recruiter;

        var created = await BuildService().Create(model);

        Assert.Equal(pipelineId, created.DefaultPipelineId);
        Assert.False(string.IsNullOrWhiteSpace(created.DefaultPipelineName));
        Assert.Equal(recruiter, created.DefaultRecruiterUserId);
        Assert.Equal("Test Admin", created.DefaultRecruiterName);
    }

    // ---------- postings opt-in (Chunk 46c) ----------

    [Fact]
    public async Task Create_CanReadPostings_DefaultsToOff_AndCanBeSwitchedOn()
    {
        var off = await BuildService().Create(NewModel("no-postings"));
        var onModel = NewModel("with-postings");
        onModel.CanReadPostings = true;
        var on = await BuildService().Create(onModel);

        Assert.False(off.CanReadPostings);
        Assert.False(Row(off.Id).CanReadPostings);
        Assert.True(on.CanReadPostings);
        Assert.True(Row(on.Id).CanReadPostings);
    }

    [Fact]
    public async Task Update_CanReadPostings_TogglesBothWays()
    {
        var created = await BuildService().Create(NewModel());

        var enabled = await BuildService().Update(created.Id, new UpdateIntegrationClientModel { Name = "n", SourceLabel = "s", CanReadPostings = true });
        Assert.True(enabled.CanReadPostings);
        Assert.True(Row(created.Id).CanReadPostings);

        var disabled = await BuildService().Update(created.Id, new UpdateIntegrationClientModel { Name = "n", SourceLabel = "s", CanReadPostings = false });
        Assert.False(disabled.CanReadPostings);
        Assert.False(Row(created.Id).CanReadPostings);
    }

    // ---------- update ----------

    [Fact]
    public async Task Update_ChangesTheEditableFields_AndNeverTheSlug()
    {
        var created = await BuildService().Create(NewModel("keep-me"));
        var recruiter = SignInAsAdmin();

        var updated = await BuildService().Update(created.Id, new UpdateIntegrationClientModel
        {
            Name = "  Renamed ",
            SourceLabel = "New label",
            Description = " desc ",
            DefaultPipelineId = DefaultPipelineId(),
            DefaultRecruiterUserId = recruiter,
        });

        Assert.Equal("Renamed", updated.Name);
        Assert.Equal("New label", updated.SourceLabel);
        Assert.Equal("desc", updated.Description);
        Assert.Equal(recruiter, updated.DefaultRecruiterUserId);
        Assert.Equal("keep-me", updated.Slug);
        Assert.Equal("keep-me", Row(created.Id).Slug);
        Assert.DoesNotContain(typeof(UpdateIntegrationClientModel).GetProperties(), x => x.Name == "Slug");
    }

    [Fact]
    public async Task Update_CanClearTheDefaults()
    {
        var model = NewModel();
        model.DefaultPipelineId = DefaultPipelineId();
        var created = await BuildService().Create(model);

        var updated = await BuildService().Update(created.Id, new UpdateIntegrationClientModel { Name = "n", SourceLabel = "s" });

        Assert.Null(updated.DefaultPipelineId);
        Assert.Null(updated.DefaultPipelineName);
        Assert.Null(Row(created.Id).DefaultPipelineId);
    }

    [Fact]
    public async Task Update_UnknownId_IsNotFound()
        => await Assert.ThrowsAsync<EntityNotFoundException>(() =>
            BuildService().Update(Guid.NewGuid(), new UpdateIntegrationClientModel { Name = "n", SourceLabel = "s" }));

    [Fact]
    public async Task Update_InvalidFields_AreRejected_AndNothingChanges()
    {
        var created = await BuildService().Create(NewModel());

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            BuildService().Update(created.Id, new UpdateIntegrationClientModel { Name = " ", SourceLabel = "s" }));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            BuildService().Update(created.Id, new UpdateIntegrationClientModel { Name = "n", SourceLabel = "s", DefaultPipelineId = Guid.NewGuid() }));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            BuildService().Update(created.Id, new UpdateIntegrationClientModel { Name = "n", SourceLabel = "s", DefaultRecruiterUserId = Guid.NewGuid() }));

        Assert.Equal("Northwind Therapy Partners", Row(created.Id).Name);
    }

    [Fact]
    public async Task Update_KeepingARecruiterWhoWasDeactivatedSince_IsNotBlocked_ButSwitchingToAnInactiveOneIs()
    {
        var recruiter = SignInAsAdmin();
        var model = NewModel();
        model.DefaultRecruiterUserId = recruiter;
        var created = await BuildService().Create(model);
        using (var context = OpenTenantContext())
        {
            context.UserAccount.Single(x => x.UserId == recruiter).IsActive = false;
            context.SaveChanges();
        }

        var renamed = await BuildService().Update(created.Id, new UpdateIntegrationClientModel { Name = "Renamed", SourceLabel = "s", DefaultRecruiterUserId = recruiter });
        Assert.Equal("Renamed", renamed.Name);

        var second = await BuildService().Create(NewModel("second"));
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            BuildService().Update(second.Id, new UpdateIntegrationClientModel { Name = "n", SourceLabel = "s", DefaultRecruiterUserId = recruiter }));
    }

    // ---------- deactivate / activate ----------

    [Fact]
    public async Task Deactivate_ThenActivate_FlipTheFlag_AndBothAreIdempotent()
    {
        var created = await BuildService().Create(NewModel());

        Assert.False((await BuildService().Deactivate(created.Id)).IsActive);
        Assert.False((await BuildService().Deactivate(created.Id)).IsActive);
        Assert.False(Row(created.Id).IsActive);

        Assert.True((await BuildService().Activate(created.Id)).IsActive);
        Assert.True((await BuildService().Activate(created.Id)).IsActive);
        Assert.True(Row(created.Id).IsActive);
    }

    [Fact]
    public async Task DeactivateAndActivate_UnknownId_AreNotFound()
    {
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().Deactivate(Guid.NewGuid()));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().Activate(Guid.NewGuid()));
    }

    [Fact]
    public async Task UpdateDeactivateAndActivate_EvictTheClientFromTheCache()
    {
        var created = await BuildService().Create(NewModel());
        var snapshot = new IntegrationClientSnapshot(created.Id, "n", "s", "l", null, null);

        foreach (var operation in new Func<Task>[]
        {
            () => BuildService().Update(created.Id, new UpdateIntegrationClientModel { Name = "n", SourceLabel = "s" }),
            () => BuildService().Deactivate(created.Id),
            () => BuildService().Activate(created.Id),
        })
        {
            _cache.Set(TenantId, snapshot);
            Assert.True(_cache.TryGet(TenantId, created.Id, out _));

            await operation();

            Assert.False(_cache.TryGet(TenantId, created.Id, out _));
        }
    }

    [Fact]
    public async Task Create_DoesNotTouchTheCacheOfOtherClients()
    {
        var other = SeedIntegrationClient("other", "Other");
        _cache.Set(TenantId, new IntegrationClientSnapshot(other, "Other", "other", "Other", null, null));

        await BuildService().Create(NewModel());

        Assert.True(_cache.TryGet(TenantId, other, out _));
    }

    // ---------- list, tokens and last seen (Admin DB) ----------

    [Fact]
    public async Task List_ReturnsClientsByName_WithTheirTokensAndTheLatestLastUsed()
    {
        var a = await BuildService().Create(NewModel("aaa", "Alpha"));
        var b = await BuildService().Create(NewModel("bbb", "Beta"));
        var older = DateTime.UtcNow.AddHours(-5);
        var newer = DateTime.UtcNow.AddMinutes(-3);
        var live = await AddToken(TenantId, a.Id, "alpha live", lastUsedAt: older, expiresAt: DateTime.UtcNow.AddDays(10));
        await AddToken(TenantId, a.Id, "alpha recent", lastUsedAt: newer);
        await AddToken(TenantId, a.Id, "alpha expired", expiresAt: DateTime.UtcNow.AddDays(-1));
        await AddToken(TenantId, b.Id, "beta unused");
        await AddToken(TenantId, null, "legacy unbound");

        var items = (await BuildService().List()).Items;

        Assert.Equal(["Alpha", "Beta"], items.Select(x => x.Name).ToArray());
        var alpha = items[0];
        Assert.Equal(3, alpha.Tokens.Count);
        Assert.Equal(newer, alpha.LastSeenAt);
        var liveToken = alpha.Tokens.Single(x => x.Id == live);
        Assert.False(liveToken.IsExpired);
        Assert.Equal(older, liveToken.LastUsedAt);
        Assert.NotNull(liveToken.ExpiresAt);
        Assert.True(alpha.Tokens.Single(x => x.Name == "alpha expired").IsExpired);
        var beta = items[1];
        Assert.Equal("beta unused", Assert.Single(beta.Tokens).Name);
        Assert.Null(beta.LastSeenAt);
    }

    [Fact]
    public async Task List_NeverExposesATokenHashOrPlaintext()
    {
        var client = await BuildService().Create(NewModel());
        await AddToken(TenantId, client.Id, "t");

        var json = System.Text.Json.JsonSerializer.Serialize((await BuildService().List()).Items);

        Assert.DoesNotContain("hash", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(nameof(AdminEntity.ApiToken.TokenHash), json);
        Assert.DoesNotContain(typeof(IntegrationClientTokenModel).GetProperties(), x => x.Name.Contains("Hash") || x.Name == "Token");
    }

    [Fact]
    public async Task List_IgnoresTokensOfAnotherTenant_EvenOnesCarryingThisClientsId()
    {
        var client = await BuildService().Create(NewModel());
        await AddToken(Guid.NewGuid(), client.Id, "foreign token with the same client id", lastUsedAt: DateTime.UtcNow);

        var listed = Assert.Single((await BuildService().List()).Items);

        Assert.Empty(listed.Tokens);
        Assert.Null(listed.LastSeenAt);
    }

    [Fact]
    public async Task ATokenCreatedThroughTheTokenService_AppearsUnderItsClient()
    {
        var client = await BuildService().Create(NewModel());
        var tokens = GetService<ApiTokenService>(OpenAdminContext(), new ApiTokenCache());

        var created = await tokens.Create(new CreateApiTokenModel { Name = "rotating", IntegrationClientId = client.Id, NeverExpires = true });

        var listed = Assert.Single((await BuildService().List()).Items);
        Assert.Equal(created.ApiToken.Id, Assert.Single(listed.Tokens).Id);
    }

    // ---------- a second tenant ----------

    private sealed record OtherTenant(Guid TenantId, IntegrationClientService Service, DbContextOptions<TenantDataContextType> Options);

    private OtherTenant BuildOtherTenant()
    {
        var tenantId = Guid.NewGuid();
        var options = new DbContextOptionsBuilder<TenantDataContextType>()
            .UseInMemoryDatabase($"second-tenant-{tenantId:N}")
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        using (var seed = TenantDataContextType.Create(options, tenantId))
        {
            seed.Database.EnsureCreated();
            new Nullref.HireHub.Services.Core.Features.Tenant.Services.TenantSeedDataService().Seed(seed).GetAwaiter().GetResult();
        }

        var context = new UserContextModel { TenantId = tenantId };
        var configuration = new ServiceConfiguration(TenantDataContextType.Create(options, tenantId), NullLoggerFactory.Instance, context);
        return new OtherTenant(tenantId, new IntegrationClientService(configuration, OpenAdminContext(), _cache), options);
    }

    [Fact]
    public async Task ASecondTenant_CannotSeeOrChangeTheFirstTenantsClient()
    {
        var mine = await BuildService().Create(NewModel("shared-slug"));
        var other = BuildOtherTenant();

        Assert.Empty((await other.Service.List()).Items);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => other.Service.Update(mine.Id, new UpdateIntegrationClientModel { Name = "hijacked", SourceLabel = "x" }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => other.Service.Deactivate(mine.Id));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => other.Service.Activate(mine.Id));

        var row = Row(mine.Id);
        Assert.Equal("Northwind Therapy Partners", row.Name);
        Assert.True(row.IsActive);
    }

    [Fact]
    public async Task ASecondTenant_CanUseTheSameSlug_WithoutAConflict_AndKeepsItsOwnTokens()
    {
        var mine = await BuildService().Create(NewModel("shared-slug"));
        await AddToken(TenantId, mine.Id, "mine");
        var other = BuildOtherTenant();

        var theirs = await other.Service.Create(NewModel("shared-slug", "Their client"));
        await AddToken(other.TenantId, theirs.Id, "theirs");

        Assert.Equal("mine", Assert.Single(Assert.Single((await BuildService().List()).Items).Tokens).Name);
        var theirList = Assert.Single((await other.Service.List()).Items);
        Assert.Equal("Their client", theirList.Name);
        Assert.Equal("theirs", Assert.Single(theirList.Tokens).Name);
    }

    [Fact]
    public async Task ASecondTenants_Deactivation_EvictsOnlyItsOwnCacheEntry()
    {
        var mine = await BuildService().Create(NewModel());
        var other = BuildOtherTenant();
        var theirs = await other.Service.Create(NewModel("theirs", "Theirs"));
        _cache.Set(TenantId, new IntegrationClientSnapshot(mine.Id, "n", "s", "l", null, null));
        _cache.Set(other.TenantId, new IntegrationClientSnapshot(theirs.Id, "n", "s", "l", null, null));

        await other.Service.Deactivate(theirs.Id);

        Assert.True(_cache.TryGet(TenantId, mine.Id, out _));
        Assert.False(_cache.TryGet(other.TenantId, theirs.Id, out _));
    }
}
