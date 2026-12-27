using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.ApiToken.Models;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.ApiToken.Services;

/// <summary>Chunk 45 - admin CRUD for API tokens. Tokens live in the Admin DB and are scoped to
/// the caller's tenant (TestBase's TenantId); "another tenant" is simply another TenantId on a row.</summary>
public class ApiTokenServiceTests : TestBase
{
    private readonly ApiTokenCache _cache = new();
    private readonly Guid _clientId;

    public ApiTokenServiceTests() => _clientId = SeedIntegrationClient();

    private ApiTokenService BuildService() => GetService<ApiTokenService>(OpenAdminContext(), _cache);

    private CreateApiTokenModel NewModel(string name = "NorthwindTherapy feed") => new() { Name = name, IntegrationClientId = _clientId };

    private List<AdminEntity.ApiToken> AllRows()
    {
        using var admin = OpenAdminContext();
        return admin.ApiToken.AsNoTracking().ToList();
    }

    [Fact]
    public async Task Create_StoresOnlyTheHashAndReturnsThePlaintextOnce()
    {
        var created = await BuildService().Create(NewModel());

        Assert.StartsWith("hh_", created.Token);
        var row = Assert.Single(AllRows());
        Assert.Equal(ApiTokenHasher.Hash(created.Token), row.TokenHash);
        Assert.Equal(64, row.TokenHash.Length);

        // No column of the stored row contains the plaintext token.
        foreach (var property in typeof(AdminEntity.ApiToken).GetProperties().Where(x => x.PropertyType == typeof(string)))
            Assert.DoesNotContain(created.Token, (string?)property.GetValue(row) ?? string.Empty);

        // ...and nothing the list returns later does either.
        var listed = (await BuildService().List()).Items;
        var json = System.Text.Json.JsonSerializer.Serialize(listed);
        Assert.DoesNotContain(created.Token, json);
        Assert.DoesNotContain(row.TokenHash, json);
    }

    [Fact]
    public async Task Create_TwoTokens_AreDistinct()
    {
        var service = BuildService();

        var first = await service.Create(NewModel("a"));
        var second = await service.Create(NewModel("b"));

        Assert.NotEqual(first.Token, second.Token);
        Assert.Equal(2, AllRows().Select(x => x.TokenHash).Distinct().Count());
    }

    [Fact]
    public async Task Create_WithNoExpiryChoice_DefaultsToAboutOneYear()
    {
        var created = await BuildService().Create(NewModel());

        Assert.NotNull(created.ApiToken.ExpiresAt);
        var expected = DateTime.UtcNow.AddDays(365);
        Assert.InRange((created.ApiToken.ExpiresAt!.Value - expected).TotalMinutes, -2, 2);
        Assert.False(created.ApiToken.IsExpired);
    }

    [Fact]
    public async Task Create_NeverExpires_StoresNoExpiry_EvenWhenADateIsAlsoSent()
    {
        var created = await BuildService().Create(new CreateApiTokenModel
        {
            IntegrationClientId = _clientId,
            Name = "forever",
            NeverExpires = true,
            ExpiresAt = DateTime.UtcNow.AddDays(3),
        });

        Assert.Null(created.ApiToken.ExpiresAt);
        Assert.Null(Assert.Single(AllRows()).ExpiresAt);
        Assert.False(created.ApiToken.IsExpired);
    }

    [Fact]
    public async Task Create_WithExplicitFutureExpiry_StoresIt()
    {
        var when = DateTime.UtcNow.AddDays(30);

        var created = await BuildService().Create(new CreateApiTokenModel { IntegrationClientId = _clientId, Name = "dated", ExpiresAt = when });

        Assert.Equal(when, created.ApiToken.ExpiresAt);
        Assert.Equal(when, Assert.Single(AllRows()).ExpiresAt);
    }

    [Fact]
    public async Task Create_ExpiryWithUnspecifiedKind_IsTreatedAsUtc()
    {
        var when = DateTime.SpecifyKind(DateTime.UtcNow.AddDays(10), DateTimeKind.Unspecified);

        var created = await BuildService().Create(new CreateApiTokenModel { IntegrationClientId = _clientId, Name = "dated", ExpiresAt = when });

        Assert.Equal(DateTimeKind.Utc, created.ApiToken.ExpiresAt!.Value.Kind);
        Assert.Equal(DateTime.SpecifyKind(when, DateTimeKind.Utc), created.ApiToken.ExpiresAt);
    }

    [Fact]
    public async Task Create_PastExpiry_IsRejectedAndStoresNothing()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            BuildService().Create(new CreateApiTokenModel { IntegrationClientId = _clientId, Name = "late", ExpiresAt = DateTime.UtcNow.AddMinutes(-1) }));

        Assert.Empty(AllRows());
    }

    [Fact]
    public async Task Create_PastExpiryWithNeverExpires_IsAccepted_BecauseTheDateIsIgnored()
    {
        var created = await BuildService().Create(new CreateApiTokenModel { IntegrationClientId = _clientId, Name = "x", NeverExpires = true, ExpiresAt = DateTime.UtcNow.AddDays(-5) });

        Assert.Null(created.ApiToken.ExpiresAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_MissingName_IsRejected(string name)
        => await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().Create(NewModel(name)));

    [Fact]
    public async Task Create_NameIsTrimmed()
    {
        var created = await BuildService().Create(NewModel("   CI feed  "));

        Assert.Equal("CI feed", created.ApiToken.Name);
        Assert.Equal("CI feed", Assert.Single(AllRows()).Name);
    }

    [Fact]
    public async Task Create_NameOfExactlyTheMaximumLength_IsAccepted_AndOneOverIsRejected()
    {
        var created = await BuildService().Create(NewModel(new string('n', 100)));
        Assert.Equal(100, created.ApiToken.Name.Length);

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().Create(NewModel(new string('n', 101))));
    }

    [Fact]
    public async Task Create_LongNameThatTrimsToWithinTheLimit_IsAccepted()
    {
        var created = await BuildService().Create(NewModel("  " + new string('n', 100) + "  "));

        Assert.Equal(100, created.ApiToken.Name.Length);
    }

    [Fact]
    public async Task Create_Description_IsTrimmed_BlankBecomesNull_AndOver500IsRejected()
    {
        var service = BuildService();

        var trimmed = await service.Create(new CreateApiTokenModel { IntegrationClientId = _clientId, Name = "a", Description = "  Feeds candidates  " });
        var blank = await service.Create(new CreateApiTokenModel { IntegrationClientId = _clientId, Name = "b", Description = "   " });
        var maximum = await service.Create(new CreateApiTokenModel { IntegrationClientId = _clientId, Name = "c", Description = new string('d', 500) });

        Assert.Equal("Feeds candidates", trimmed.ApiToken.Description);
        Assert.Null(blank.ApiToken.Description);
        Assert.Equal(500, maximum.ApiToken.Description!.Length);
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            service.Create(new CreateApiTokenModel { IntegrationClientId = _clientId, Name = "e", Description = new string('d', 501) }));
    }

    [Fact]
    public async Task Create_RecordsTheCreatorsDisplayName_AndNothingWhenThereIsNoUser()
    {
        var anonymous = await BuildService().Create(NewModel("no user"));
        Assert.Null(anonymous.ApiToken.CreatedBy);

        SignInAsAdmin();
        var signedIn = await BuildService().Create(NewModel("with user"));

        Assert.Equal("Test Admin", signedIn.ApiToken.CreatedBy);
        Assert.Equal("Test Admin", (await BuildService().List()).Items.Single(x => x.Name == "with user").CreatedBy);
    }

    [Fact]
    public async Task Create_RowBelongsToTheCallersTenant()
    {
        await BuildService().Create(NewModel());

        Assert.Equal(TenantId, Assert.Single(AllRows()).TenantId);
    }

    [Fact]
    public async Task List_ReturnsOnlyTheCallersTenant_NewestFirst_WithoutTheHash()
    {
        var service = BuildService();
        var older = await service.Create(NewModel("older"));
        await Task.Delay(30);
        var newer = await service.Create(NewModel("newer"));

        using (var admin = OpenAdminContext())
        {
            admin.ApiToken.Add(new AdminEntity.ApiToken { TenantId = Guid.NewGuid(), Name = "someone else's", TokenHash = ApiTokenHasher.Hash("other") });
            await admin.SaveChangesAsync();
        }

        var items = (await BuildService().List()).Items;

        Assert.Equal([newer.ApiToken.Id, older.ApiToken.Id], items.Select(x => x.Id).ToArray());
        Assert.DoesNotContain(items, x => x.Name == "someone else's");
        Assert.DoesNotContain(typeof(ApiTokenModel).GetProperties(), x => x.Name.Contains("Hash", StringComparison.OrdinalIgnoreCase) || x.Name == "Token");
    }

    [Fact]
    public async Task List_FlagsExpiredTokens()
    {
        using (var admin = OpenAdminContext())
        {
            admin.ApiToken.Add(new AdminEntity.ApiToken { TenantId = TenantId, Name = "old", TokenHash = ApiTokenHasher.Hash("old"), ExpiresAt = DateTime.UtcNow.AddDays(-1) });
            admin.ApiToken.Add(new AdminEntity.ApiToken { TenantId = TenantId, Name = "live", TokenHash = ApiTokenHasher.Hash("live"), ExpiresAt = DateTime.UtcNow.AddDays(1) });
            admin.ApiToken.Add(new AdminEntity.ApiToken { TenantId = TenantId, Name = "forever", TokenHash = ApiTokenHasher.Hash("forever") });
            await admin.SaveChangesAsync();
        }

        var items = (await BuildService().List()).Items.ToDictionary(x => x.Name);

        Assert.True(items["old"].IsExpired);
        Assert.False(items["live"].IsExpired);
        Assert.False(items["forever"].IsExpired);
    }

    [Fact]
    public async Task Delete_OwnToken_RemovesItAndEvictsItFromTheCache()
    {
        var created = await BuildService().Create(NewModel());
        var hash = ApiTokenHasher.Hash(created.Token);
        _cache.Set(hash, new ApiTokenIdentity(created.ApiToken.Id, TenantId, "n", null, _clientId));

        await BuildService().Delete(created.ApiToken.Id);

        Assert.Empty(AllRows());
        Assert.False(_cache.TryGet(hash, out _));
    }

    [Fact]
    public async Task Delete_AnotherTenantsToken_IsNotFoundAndLeavesItAlone()
    {
        Guid otherId;
        using (var admin = OpenAdminContext())
        {
            var other = new AdminEntity.ApiToken { TenantId = Guid.NewGuid(), Name = "theirs", TokenHash = ApiTokenHasher.Hash("theirs") };
            admin.ApiToken.Add(other);
            await admin.SaveChangesAsync();
            otherId = other.Id;
        }

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().Delete(otherId));

        Assert.Single(AllRows());
    }

    [Fact]
    public async Task Delete_UnknownId_IsNotFound()
        => await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().Delete(Guid.NewGuid()));

    // ---------- Chunk 46b: tokens are bound to an integration client ----------

    [Fact]
    public async Task Create_StoresTheClientBinding_AndReturnsItsIdAndName()
    {
        var created = await BuildService().Create(NewModel());

        Assert.Equal(_clientId, created.ApiToken.IntegrationClientId);
        Assert.Equal("Board A", created.ApiToken.IntegrationClientName);
        Assert.Equal(_clientId, Assert.Single(AllRows()).IntegrationClientId);
    }

    [Fact]
    public async Task Create_EmptyClientId_IsRejectedByModelValidation_AndNothingIsStored()
    {
        var ex = await Assert.ThrowsAsync<RequestValidationException>(() =>
            BuildService().Create(new CreateApiTokenModel { Name = "x", IntegrationClientId = Guid.Empty }));

        Assert.Contains(nameof(CreateApiTokenModel.IntegrationClientId), ex.Errors.Keys);
        Assert.Empty(AllRows());
    }

    [Fact]
    public async Task Create_UnknownClient_IsRejectedWithAFieldError_AndNothingIsStored()
    {
        var ex = await Assert.ThrowsAsync<RequestValidationException>(() =>
            BuildService().Create(new CreateApiTokenModel { Name = "x", IntegrationClientId = Guid.NewGuid() }));

        Assert.Contains(nameof(CreateApiTokenModel.IntegrationClientId), ex.Errors.Keys);
        Assert.Empty(AllRows());
    }

    [Fact]
    public async Task Create_ClientOfAnotherTenant_IsRejected_BecauseItIsNotInTheCallersSchema()
    {
        // A second tenant: its own tenant database (and so its own client), the same Admin database.
        var otherTenantId = Guid.NewGuid();
        var otherOptions = new DbContextOptionsBuilder<TenantDataContextType>()
            .UseInMemoryDatabase($"other-tenant-{otherTenantId:N}")
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        Guid foreignClientId;
        using (var other = TenantDataContextType.Create(otherOptions, otherTenantId))
        {
            other.Database.EnsureCreated();
            var client = new TenantEntity.IntegrationClient { Name = "Theirs", Slug = "theirs", SourceLabel = "Theirs" };
            other.IntegrationClient.Add(client);
            other.SaveChanges();
            foreignClientId = client.Id;
        }

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            BuildService().Create(new CreateApiTokenModel { Name = "x", IntegrationClientId = foreignClientId }));

        Assert.Empty(AllRows());
    }

    [Fact]
    public async Task Create_ForAnInactiveClient_IsAllowed_TheClientIsSimplyBlockedUntilActivated()
    {
        var inactive = SeedIntegrationClient("paused", "Paused", isActive: false);

        var created = await BuildService().Create(new CreateApiTokenModel { Name = "x", IntegrationClientId = inactive });

        Assert.Equal(inactive, created.ApiToken.IntegrationClientId);
    }

    [Fact]
    public async Task List_ShowsEachTokensClientName_AndNullForALegacyUnboundToken()
    {
        var other = SeedIntegrationClient("board-b", "Board B");
        await BuildService().Create(NewModel("bound to A"));
        await BuildService().Create(new CreateApiTokenModel { Name = "bound to B", IntegrationClientId = other });
        using (var admin = OpenAdminContext())
        {
            admin.ApiToken.Add(new AdminEntity.ApiToken { TenantId = TenantId, Name = "legacy", TokenHash = ApiTokenHasher.Hash("legacy") });
            // A binding to a client that no longer resolves must not break the list either.
            admin.ApiToken.Add(new AdminEntity.ApiToken { TenantId = TenantId, Name = "dangling", TokenHash = ApiTokenHasher.Hash("dangling"), IntegrationClientId = Guid.NewGuid() });
            await admin.SaveChangesAsync();
        }

        var items = (await BuildService().List()).Items.ToDictionary(x => x.Name);

        Assert.Equal("Board A", items["bound to A"].IntegrationClientName);
        Assert.Equal("Board B", items["bound to B"].IntegrationClientName);
        Assert.Equal(other, items["bound to B"].IntegrationClientId);
        Assert.Null(items["legacy"].IntegrationClientId);
        Assert.Null(items["legacy"].IntegrationClientName);
        Assert.NotNull(items["dangling"].IntegrationClientId);
        Assert.Null(items["dangling"].IntegrationClientName);
    }
}
