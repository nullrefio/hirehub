using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Utilities;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Services;
using Nullref.HireHub.Services.Core.Features.StaffAction.Services;
using Nullref.HireHub.Services.Core.Features.StaffPassword.Models;
using Nullref.HireHub.Services.Core.Features.StaffPassword.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Email.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Integration.Services;

/// <summary>M20: /users (INTEGRATION-API-SPEC.md 6.7) with two clients, a second tenant's email and the set-password flow.</summary>
public class IntegrationUserServiceTests : IntegrationServiceTestBase
{
    private const string StrongPassword = "Str0ng!Passw0rd#42";

    private readonly FakeEmailSender _sender = new();

    public IntegrationUserServiceTests()
    {
        EnableUsers(ClientA);
        EnableUsers(ClientB);
    }

    private void EnableUsers(Guid clientId, bool enabled = true)
    {
        using var context = OpenTenantContext();
        context.IntegrationClient.Single(x => x.Id == clientId).CanManageUsers = enabled;
        context.SaveChanges();
    }

    private void Configure(Guid clientId, Action<TenantEntity.IntegrationClient> change)
    {
        using var context = OpenTenantContext();
        change(context.IntegrationClient.Single(x => x.Id == clientId));
        context.SaveChanges();
    }

    /// <summary>The services under test share ONE tracked tenant context, so a change made behind their back through another context would
    /// not be seen: arrange through the shared one.</summary>
    private void Shared(Action<TenantDataContextType> change)
    {
        change(serviceConfiguration.TenantContext);
        serviceConfiguration.TenantContext.SaveChanges();
    }

    private Guid RoleIdOf(string name)
    {
        using var context = OpenTenantContext();
        return context.Role.AsNoTracking().First(x => x.Name == name).Id;
    }

    private IntegrationUserService Users(Guid clientId)
    {
        var context = ContextFor(clientId);
        var audit = GetService<AuditService>(context);
        var provider = new ServiceCollection().BuildServiceProvider();
        var tokens = GetService<StaffActionTokenService>(GetJobAuthorizationService(), audit, GetTransitionRuleEvaluationService(), provider);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["PublicSiteBaseUrl"] = SiteBaseUrl }).Build();
        var password = GetService<StaffPasswordService>(OpenAdminContext(), tokens, _sender, audit, config);
        return GetService<IntegrationUserService>(OpenAdminContext(), context, password, audit);
    }

    private StaffPasswordService Passwords()
    {
        var context = ContextFor(ClientA);
        var audit = GetService<AuditService>(context);
        var tokens = GetService<StaffActionTokenService>(GetJobAuthorizationService(), audit, GetTransitionRuleEvaluationService(), new ServiceCollection().BuildServiceProvider());
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["PublicSiteBaseUrl"] = SiteBaseUrl }).Build();
        return GetService<StaffPasswordService>(OpenAdminContext(), tokens, _sender, audit, config);
    }

    private static UpsertIntegrationUserModel Body(string email = "sam@example.com", string first = "Sam", string last = "Lee", List<string>? roles = null,
        bool? isActive = null, DateTime? sourceUpdatedAt = null)
        => new() { Email = email, FirstName = first, LastName = last, ExternalRoles = roles, IsActive = isActive, SourceUpdatedAt = sourceUpdatedAt };

    private TenantEntity.UserAccount Account(Guid userId)
    {
        using var context = OpenTenantContext();
        return context.UserAccount.AsNoTracking().Single(x => x.UserId == userId);
    }

    private Guid SeedNative(string email, params Guid[] roles)
    {
        using var context = OpenTenantContext();
        var account = new TenantEntity.UserAccount { Email = email, FirstName = "Native", LastName = "Person", RoleList = roles.ToList(), PasswordHash = "x" };
        context.UserAccount.Add(account);
        context.SaveChanges();
        return account.UserId;
    }

    // ---------- opt-in ----------

    [Fact]
    public async Task EveryCall_WithoutTheUsersFlag_IsRefused403()
    {
        EnableUsers(ClientA, false);

        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => Users(ClientA).Upsert("u-1", Body()));
        Assert.Equal("users_not_enabled", ex.Code);
        Assert.Equal("users_not_enabled", (await Assert.ThrowsAsync<CodedForbiddenException>(() => Users(ClientA).Get("u-1"))).Code);
    }

    // ---------- create / idempotency ----------

    [Fact]
    public async Task Upsert_NewUser_CreatesAPasswordlessActiveAccount_WithReferenceMappingAndInvite()
    {
        var result = await Users(ClientA).Upsert("u-1", Body(email: "Sam@Example.com"));

        Assert.True(result.Created);
        Assert.True(result.IsActive);
        Assert.False(result.HasPassword);
        Assert.True(result.InviteSent);
        Assert.Equal("sam@example.com", result.Email);

        var account = Account(result.UserId);
        Assert.Null(account.PasswordHash);
        using var tenant = OpenTenantContext();
        var reference = Assert.Single(tenant.ExternalReference);
        Assert.Equal(ClientA, reference.IntegrationClientId);
        Assert.Equal(ExternalEntityTypeConstants.User, reference.EntityType);
        Assert.Equal(result.UserId, reference.LocalId);
        using var admin = OpenAdminContext();
        Assert.Single(admin.UserMapping.Where(x => x.Email == "sam@example.com" && x.TenantId == TenantId));

        var mail = Assert.Single(_sender.Sent);
        Assert.Equal("sam@example.com", mail.ToEmail);
        Assert.Contains($"{SiteBaseUrl}/set-password/{TenantSlug}#token=", mail.Body);
    }

    [Fact]
    public async Task Upsert_Replay_IsIdempotent_NoSecondAccountOrInvite()
    {
        var first = await Users(ClientA).Upsert("u-1", Body());
        var second = await Users(ClientA).Upsert("u-1", Body());

        Assert.False(second.Created);
        Assert.Equal(first.UserId, second.UserId);
        Assert.False(second.InviteSent);
        Assert.Single(_sender.Sent);
        using var tenant = OpenTenantContext();
        Assert.Equal(1, tenant.UserAccount.Count(x => x.Email == "sam@example.com"));
    }

    [Fact]
    public async Task Upsert_NoInvitesFlag_CreatesWithoutEmail()
    {
        Configure(ClientA, x => x.SendUserInvites = false);

        var result = await Users(ClientA).Upsert("u-1", Body());

        Assert.False(result.InviteSent);
        Assert.Empty(_sender.Sent);
    }

    [Fact]
    public async Task Upsert_Update_ChangesNameAndKeepsEmailLocked()
    {
        var created = await Users(ClientA).Upsert("u-1", Body());

        var updated = await Users(ClientA).Upsert("u-1", Body(first: "Samantha"));
        Assert.Equal("Samantha", Account(created.UserId).FirstName);
        Assert.Equal("Samantha", updated.FirstName);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Users(ClientA).Upsert("u-1", Body(email: "other@example.com")));
        Assert.Equal("email_cannot_change", ex.Code);
    }

    [Fact]
    public async Task Upsert_StaleSourceUpdatedAt_IsIgnored()
    {
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        var created = await Users(ClientA).Upsert("u-1", Body(first: "Newer", sourceUpdatedAt: t));

        var stale = await Users(ClientA).Upsert("u-1", Body(first: "Older", sourceUpdatedAt: t.AddHours(-1)));

        Assert.False(stale.Applied);
        Assert.Equal("Newer", Account(created.UserId).FirstName);
    }

    // ---------- matching and conflicts ----------

    [Fact]
    public async Task Upsert_EmailOfANativeUser_Is409_AndTheAccountIsUntouched()
    {
        var native = SeedNative("sam@example.com", RecruiterRoleId);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Users(ClientA).Upsert("u-1", Body(first: "Hijack")));

        Assert.Equal("email_belongs_to_non_integration_user", ex.Code);
        Assert.Equal("Native", Account(native).FirstName);
        using var tenant = OpenTenantContext();
        Assert.Empty(tenant.ExternalReference);
    }

    [Fact]
    public async Task Upsert_EmailOfANativeUser_IsLinkedWhenAllowed_AddingRolesButNeverChangingTheAccount()
    {
        Configure(ClientA, x =>
        {
            x.LinkExistingUsers = true;
            x.UserRoleMapping = [new TenantEntity.IntegrationClientUserRole { ExternalRole = "viewer", RoleId = RoleIdOf("Manager") }];
        });
        var native = SeedNative("sam@example.com", RecruiterRoleId);

        var result = await Users(ClientA).Upsert("u-1", Body(first: "Other", roles: ["viewer"]));

        Assert.True(result.Created);
        Assert.True(result.MatchedExisting);
        Assert.Equal(native, result.UserId);
        var account = Account(native);
        Assert.Equal("Native", account.FirstName);
        Assert.Equal("x", account.PasswordHash);
        Assert.Contains(RecruiterRoleId, account.RoleList);
        Assert.Contains(RoleIdOf("Manager"), account.RoleList);
        Assert.Empty(_sender.Sent);
    }

    [Fact]
    public async Task Upsert_PrivilegedNativeUser_IsNeverLinked()
    {
        Configure(ClientA, x => x.LinkExistingUsers = true);
        SeedNative("sam@example.com", AdminRoleId);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Users(ClientA).Upsert("u-1", Body()));

        Assert.Equal("user_is_privileged", ex.Code);
    }

    [Fact]
    public async Task Upsert_EmailLinkedToAnotherClient_Is409()
    {
        await Users(ClientA).Upsert("a-1", Body());

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Users(ClientB).Upsert("b-1", Body()));

        Assert.Equal("email_belongs_to_another_integration_user", ex.Code);
    }

    [Fact]
    public async Task Upsert_EmailOfAnotherTenantsUser_Is409_NotLinked()
    {
        using (var admin = OpenAdminContext())
        {
            admin.UserMapping.Add(new AdminEntity.UserMapping { Email = "sam@example.com", TenantId = Guid.NewGuid() });
            admin.SaveChanges();
        }

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Users(ClientA).Upsert("u-1", Body()));

        Assert.Equal("email_belongs_to_non_integration_user", ex.Code);
    }

    // ---------- roles ----------

    [Fact]
    public async Task Roles_Default_IsTheSeededManagerRole()
    {
        var result = await Users(ClientA).Upsert("u-1", Body());

        Assert.Equal(["Manager"], result.Roles.Select(x => x.Name).ToList());
    }

    [Fact]
    public async Task Roles_Mapped_AreGranted_CaseInsensitively()
    {
        Configure(ClientA, x => x.UserRoleMapping = [new TenantEntity.IntegrationClientUserRole { ExternalRole = "Recruiter", RoleId = RecruiterRoleId }]);

        var result = await Users(ClientA).Upsert("u-1", Body(roles: ["RECRUITER"]));

        Assert.Equal(["Recruiter"], result.Roles.Select(x => x.Name).ToList());
        Assert.Equal(["RECRUITER"], result.ExternalRoles);
    }

    [Fact]
    public async Task Roles_Unmapped_Is422_AndNothingIsCreated()
    {
        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Users(ClientA).Upsert("u-1", Body(roles: ["owner"])));

        Assert.Equal("role_not_mapped", ex.Code);
        using var tenant = OpenTenantContext();
        Assert.Empty(tenant.UserAccount.Where(x => x.Email == "sam@example.com"));
        Assert.Empty(tenant.ExternalReference);
    }

    [Fact]
    public async Task Roles_MappedToAnAdministrativeRole_AreRefusedAtPushTime_EvenIfSavedBefore()
    {
        Configure(ClientA, x => x.UserRoleMapping = [new TenantEntity.IntegrationClientUserRole { ExternalRole = "boss", RoleId = AdminRoleId }]);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Users(ClientA).Upsert("u-1", Body(roles: ["boss"])));

        Assert.Equal("role_not_allowed_for_integration", ex.Code);
    }

    [Fact]
    public async Task Roles_OnUpdate_OnlyManagedRolesAreReplaced_HandGivenRolesAreKept()
    {
        Configure(ClientA, x => x.UserRoleMapping = [new TenantEntity.IntegrationClientUserRole { ExternalRole = "recruiter", RoleId = RecruiterRoleId }]);
        var created = await Users(ClientA).Upsert("u-1", Body());   // default Manager
        var custom = Guid.NewGuid();
        Shared(context =>
        {
            var role = new TenantEntity.Role { Name = "Hand given", Permissions = [] };
            context.Role.Add(role);
            context.SaveChanges();
            custom = role.Id;
            context.UserAccount.Single(x => x.UserId == created.UserId).RoleList = [.. context.UserAccount.Single(x => x.UserId == created.UserId).RoleList, custom];
        });

        var unchanged = await Users(ClientA).Upsert("u-1", Body());   // roles omitted: untouched
        Assert.Contains(custom, Account(created.UserId).RoleList);

        await Users(ClientA).Upsert("u-1", Body(roles: ["recruiter"]));

        var roles = Account(created.UserId).RoleList;
        Assert.Contains(custom, roles);
        Assert.Contains(RecruiterRoleId, roles);
        Assert.DoesNotContain(RoleIdOf("Manager"), roles);
        Assert.NotNull(unchanged);
    }

    // ---------- deactivate / reactivate ----------

    [Fact]
    public async Task Deactivate_KeepsTheAccount_RevokesMobileSessions_IsIdempotent_AndReactivateRestores()
    {
        var created = await Users(ClientA).Upsert("u-1", Body());
        Guid partyId;
        using (var context = OpenTenantContext())
        {
            var party = new TenantEntity.Party { StaffUserId = created.UserId };
            context.Party.Add(party);
            context.SaveChanges();
            partyId = party.Id;
            context.MobileSession.Add(new TenantEntity.MobileSession
            {
                PartyId = partyId, Kind = MobileSessionKindConstants.Staff, RefreshTokenHash = "h", DeviceId = "d", AppVersion = "1", ExpiresAt = DateTime.UtcNow.AddDays(5),
            });
            context.SaveChanges();
        }

        var off = await Users(ClientA).Deactivate("u-1");
        var again = await Users(ClientA).Deactivate("u-1");

        Assert.False(off.IsActive);
        Assert.False(again.IsActive);
        Assert.False(Account(created.UserId).IsActive);
        using (var context = OpenTenantContext())
        {
            var session = context.MobileSession.AsNoTracking().Single(x => x.PartyId == partyId);
            Assert.NotNull(session.RevokedAt);
            Assert.Equal(TenantEntity.MobileSessionRevokedReasons.AccountDisabled, session.RevokedReason);
        }

        var on = await Users(ClientA).Reactivate("u-1");
        Assert.True(on.IsActive);
        Assert.True(Account(created.UserId).IsActive);
    }

    [Fact]
    public async Task Deactivate_ReassignsNothing()
    {
        var created = await Users(ClientA).Upsert("u-1", Body());
        var job = SeedNativeJob();
        var ticketId = SeedTicket(job.Id);
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == ticketId).AssignedToUserId = created.UserId;
            context.SaveChanges();
        }

        await Users(ClientA).Deactivate("u-1");

        using var check = OpenTenantContext();
        Assert.Equal(created.UserId, check.Ticket.AsNoTracking().Single(x => x.Id == ticketId).AssignedToUserId);
    }

    [Fact]
    public async Task Reactivate_AnAccountAnAdminDisabled_Is409()
    {
        var created = await Users(ClientA).Upsert("u-1", Body());
        Shared(context => context.UserAccount.Single(x => x.UserId == created.UserId).IsActive = false);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Users(ClientA).Reactivate("u-1"));
        Assert.Equal("user_disabled_in_hirehub", ex.Code);

        var explicitOn = await Assert.ThrowsAsync<ConflictException>(() => Users(ClientA).Upsert("u-1", Body(isActive: true)));
        Assert.Equal("user_disabled_in_hirehub", explicitOn.Code);
        Assert.False((await Users(ClientA).Upsert("u-1", Body())).IsActive);
    }

    [Fact]
    public async Task Upsert_OmittedIsActive_NeverReactivates_ExplicitTrueDoes()
    {
        await Users(ClientA).Upsert("u-1", Body());
        await Users(ClientA).Deactivate("u-1");

        Assert.False((await Users(ClientA).Upsert("u-1", Body())).IsActive);
        Assert.True((await Users(ClientA).Upsert("u-1", Body(isActive: true))).IsActive);
    }

    [Fact]
    public async Task PrivilegedUser_IsNeverRenamedOrDeactivatedByTheIntegration()
    {
        Configure(ClientA, x => x.LinkExistingUsers = true);
        var created = await Users(ClientA).Upsert("u-1", Body());
        Shared(context => context.UserAccount.Single(x => x.UserId == created.UserId).RoleList.Add(AdminRoleId));

        Assert.Equal("user_is_privileged", (await Assert.ThrowsAsync<ConflictException>(() => Users(ClientA).Upsert("u-1", Body(first: "Renamed")))).Code);
        Assert.Equal("user_is_privileged", (await Assert.ThrowsAsync<ConflictException>(() => Users(ClientA).Deactivate("u-1"))).Code);
        Assert.True(Account(created.UserId).IsActive);
    }

    // ---------- isolation ----------

    [Fact]
    public async Task AnotherClientsExternalId_IsIndistinguishableFromAnUnknownOne()
    {
        await Users(ClientA).Upsert("u-1", Body());

        var unknown = await Assert.ThrowsAsync<CodedNotFoundException>(() => Users(ClientB).Get("nope"));
        var foreign = await Assert.ThrowsAsync<CodedNotFoundException>(() => Users(ClientB).Get("u-1"));
        Assert.Equal("user_not_found", unknown.Code);
        Assert.Equal(unknown.Code, foreign.Code);
        await Assert.ThrowsAsync<CodedNotFoundException>(() => Users(ClientB).Deactivate("u-1"));
        await Assert.ThrowsAsync<CodedNotFoundException>(() => Users(ClientB).Reactivate("u-1"));
    }

    [Fact]
    public async Task SameExternalIdOnTwoClients_AreTwoUsers()
    {
        var a = await Users(ClientA).Upsert("same", Body(email: "a@example.com"));
        var b = await Users(ClientB).Upsert("same", Body(email: "b@example.com"));

        Assert.NotEqual(a.UserId, b.UserId);
        Assert.Equal("a@example.com", (await Users(ClientA).Get("same")).Email);
    }

    [Fact]
    public async Task List_ShowsOnlyThisClientsUsers_AndFiltersByIsActive()
    {
        await Users(ClientA).Upsert("a-1", Body(email: "a1@example.com"));
        await Users(ClientA).Upsert("a-2", Body(email: "a2@example.com"));
        await Users(ClientB).Upsert("b-1", Body(email: "b1@example.com"));
        await Users(ClientA).Deactivate("a-2");

        var all = await Users(ClientA).List(new ListIntegrationUsersModel());
        var inactive = await Users(ClientA).List(new ListIntegrationUsersModel { IsActive = false });

        Assert.Equal(2, all.Items.Count);
        Assert.Equal(["a-2"], inactive.Items.Select(x => x.ExternalId).ToList());
    }

    // ---------- batch ----------

    [Fact]
    public async Task Batch_ReportsPerItem_AndAFailureDoesNotStopTheRest()
    {
        var result = await Users(ClientA).UpsertBatch(new BatchUpsertIntegrationUsersModel
        {
            Items =
            [
                new BatchIntegrationUserItemModel { ExternalId = "b-1", Email = "b1@example.com", FirstName = "A", LastName = "B" },
                new BatchIntegrationUserItemModel { ExternalId = "b-2", Email = "b2@example.com", FirstName = "A", LastName = "B", ExternalRoles = ["nope"] },
                new BatchIntegrationUserItemModel { ExternalId = "b-1", Email = "b1@example.com", FirstName = "A", LastName = "B" },
                new BatchIntegrationUserItemModel { ExternalId = "b-4", Email = "b4@example.com", FirstName = "A", LastName = "B" },
            ],
        });

        Assert.Equal(2, result.Succeeded);
        Assert.Equal(2, result.Failed);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[0].Status);
        Assert.Equal("role_not_mapped", result.Items[1].Error!.Code);
        Assert.Equal(422, result.Items[1].Error!.Status);
        Assert.Equal("duplicate_in_batch", result.Items[2].Error!.Code);
        Assert.Equal(IntegrationBatchItemStatusConstants.Created, result.Items[3].Status);
    }

    // ---------- state batches (users:deactivate / users:reactivate / users:invite) ----------

    private static IntegrationUserActionBatchModel Actions(params string[] externalIds)
        => new() { Items = externalIds.Select(x => new IntegrationUserActionItemModel { ExternalId = x }).ToList() };

    [Fact]
    public async Task DeactivateBatch_ReportsPerItem_AndAFailureDoesNotStopTheRest()
    {
        var first = await Users(ClientA).Upsert("u-1", Body(email: "u1@example.com"));
        await Users(ClientA).Upsert("u-2", Body(email: "u2@example.com"));
        var boss = await Users(ClientA).Upsert("u-3", Body(email: "u3@example.com"));
        Shared(context => context.UserAccount.Single(x => x.UserId == boss.UserId).RoleList.Add(AdminRoleId));
        await Users(ClientA).Deactivate("u-2");

        var result = await Users(ClientA).DeactivateBatch(Actions("u-1", "ghost", "u-3", "u-1", "u-2", "bad id"));

        Assert.Equal(2, result.Succeeded);
        Assert.Equal(4, result.Failed);
        Assert.Equal(6, result.Items.Count);

        Assert.Equal("u-1", result.Items[0].ExternalId);
        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, result.Items[0].Status);
        Assert.False(result.Items[0].User!.IsActive);
        Assert.Null(result.Items[0].Error);

        Assert.Equal(IntegrationBatchItemStatusConstants.Failed, result.Items[1].Status);
        Assert.Equal("user_not_found", result.Items[1].Error!.Code);
        Assert.Equal(404, result.Items[1].Error!.Status);
        Assert.Null(result.Items[1].User);

        Assert.Equal("user_is_privileged", result.Items[2].Error!.Code);
        Assert.Equal(409, result.Items[2].Error!.Status);

        Assert.Equal("duplicate_in_batch", result.Items[3].Error!.Code);
        Assert.Equal(422, result.Items[3].Error!.Status);

        Assert.Equal(IntegrationBatchItemStatusConstants.Ignored, result.Items[4].Status);   // already inactive: nothing changed
        Assert.False(result.Items[4].User!.IsActive);

        Assert.Equal("validation_failed", result.Items[5].Error!.Code);
        Assert.Equal(422, result.Items[5].Error!.Status);

        Assert.False(Account(first.UserId).IsActive);
        Assert.True(Account(boss.UserId).IsActive);
    }

    [Fact]
    public async Task DeactivateBatch_RevokesMobileSessions_AndIsAudited_OnlyForRealChanges()
    {
        var created = await Users(ClientA).Upsert("u-1", Body());
        Guid partyId;
        using (var context = OpenTenantContext())
        {
            var party = new TenantEntity.Party { StaffUserId = created.UserId };
            context.Party.Add(party);
            context.SaveChanges();
            partyId = party.Id;
            context.MobileSession.Add(new TenantEntity.MobileSession
            {
                PartyId = partyId, Kind = MobileSessionKindConstants.Staff, RefreshTokenHash = "h", DeviceId = "d", AppVersion = "1", ExpiresAt = DateTime.UtcNow.AddDays(5),
            });
            context.SaveChanges();
        }

        await Users(ClientA).DeactivateBatch(Actions("u-1"));
        var again = await Users(ClientA).DeactivateBatch(Actions("u-1"));

        Assert.Equal(IntegrationBatchItemStatusConstants.Ignored, again.Items.Single().Status);
        using var check = OpenTenantContext();
        Assert.NotNull(check.MobileSession.AsNoTracking().Single(x => x.PartyId == partyId).RevokedAt);
        var updates = check.AuditEntry.AsNoTracking().Count(x => x.SubjectType == AuditSubjectTypeConstants.UserAccount && x.SubjectId == created.UserId && x.Action == AuditActionConstants.Update);
        Assert.Equal(1, updates);
    }

    [Fact]
    public async Task ReactivateBatch_ReportsPerItem_AnAdminDisabledAccountStaysDisabled()
    {
        var a = await Users(ClientA).Upsert("u-1", Body(email: "u1@example.com"));
        await Users(ClientA).Upsert("u-2", Body(email: "u2@example.com"));
        var c = await Users(ClientA).Upsert("u-3", Body(email: "u3@example.com"));
        await Users(ClientA).Deactivate("u-1");
        Shared(context => context.UserAccount.Single(x => x.UserId == c.UserId).IsActive = false);   // disabled by an administrator, not by the integration

        var result = await Users(ClientA).ReactivateBatch(Actions("u-1", "u-2", "u-3", "ghost", "u-1"));

        Assert.Equal(2, result.Succeeded);
        Assert.Equal(3, result.Failed);
        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, result.Items[0].Status);
        Assert.True(result.Items[0].User!.IsActive);
        Assert.Equal(IntegrationBatchItemStatusConstants.Ignored, result.Items[1].Status);   // already active
        Assert.Equal("user_disabled_in_hirehub", result.Items[2].Error!.Code);
        Assert.Equal(409, result.Items[2].Error!.Status);
        Assert.Equal("user_not_found", result.Items[3].Error!.Code);
        Assert.Equal("duplicate_in_batch", result.Items[4].Error!.Code);
        Assert.True(Account(a.UserId).IsActive);
        Assert.False(Account(c.UserId).IsActive);
    }

    [Fact]
    public async Task SendInviteBatch_SendsWhileThereIsNoPassword_IgnoresWhenNoneIsNeeded_AndFailsInactiveUsers()
    {
        await Users(ClientA).Upsert("u-1", Body(email: "u1@example.com"));
        var withPassword = await Users(ClientA).Upsert("u-2", Body(email: "u2@example.com"));
        await Users(ClientA).Upsert("u-3", Body(email: "u3@example.com"));
        Shared(context => context.UserAccount.Single(x => x.UserId == withPassword.UserId).PasswordHash = "x");
        await Users(ClientA).Deactivate("u-3");
        var before = _sender.Sent.Count;

        var result = await Users(ClientA).SendInviteBatch(Actions("u-1", "u-2", "u-3", "ghost", "u-1"));

        Assert.Equal(2, result.Succeeded);
        Assert.Equal(3, result.Failed);
        Assert.Equal(IntegrationBatchItemStatusConstants.Updated, result.Items[0].Status);
        Assert.True(result.Items[0].User!.InviteSent);
        Assert.Equal(IntegrationBatchItemStatusConstants.Ignored, result.Items[1].Status);
        Assert.False(result.Items[1].User!.InviteSent);
        Assert.Equal("user_inactive", result.Items[2].Error!.Code);
        Assert.Equal(409, result.Items[2].Error!.Status);
        Assert.Equal("user_not_found", result.Items[3].Error!.Code);
        Assert.Equal("duplicate_in_batch", result.Items[4].Error!.Code);
        Assert.Equal(before + 1, _sender.Sent.Count);
    }

    [Fact]
    public async Task SendInviteBatch_WithInvitesOff_FailsEveryItem409_ButTheCallStillSucceeds()
    {
        Configure(ClientA, x => x.SendUserInvites = false);
        await Users(ClientA).Upsert("u-1", Body());

        var result = await Users(ClientA).SendInviteBatch(Actions("u-1"));

        Assert.Equal(1, result.Failed);
        Assert.Equal("invites_disabled", result.Items.Single().Error!.Code);
        Assert.Equal(409, result.Items.Single().Error!.Status);
    }

    [Fact]
    public async Task StateBatches_AnotherClientsExternalId_IsUserNotFound_AndNothingChanges()
    {
        var created = await Users(ClientA).Upsert("u-1", Body());

        var result = await Users(ClientB).DeactivateBatch(Actions("u-1"));

        Assert.Equal("user_not_found", result.Items.Single().Error!.Code);
        Assert.True(Account(created.UserId).IsActive);
    }

    [Fact]
    public async Task StateBatches_EnvelopeIsValidated_AndTheUsersFlagRefusesTheWholeCall()
    {
        var tooMany = Actions(Enumerable.Range(0, IntegrationUserActionBatchModel.MaxItems + 1).Select(i => $"u-{i}").ToArray());

        foreach (var call in new Func<IntegrationUserActionBatchModel, Task<IntegrationUserBatchResultModel>>[]
                 { m => Users(ClientA).DeactivateBatch(m), m => Users(ClientA).ReactivateBatch(m), m => Users(ClientA).SendInviteBatch(m) })
        {
            await Assert.ThrowsAsync<RequestValidationException>(() => call(new IntegrationUserActionBatchModel { Items = [] }));
            await Assert.ThrowsAsync<RequestValidationException>(() => call(tooMany));
            await Assert.ThrowsAsync<RequestValidationException>(() => call(new IntegrationUserActionBatchModel { Items = [null!] }));
        }

        EnableUsers(ClientA, false);
        Assert.Equal("users_not_enabled", (await Assert.ThrowsAsync<CodedForbiddenException>(() => Users(ClientA).DeactivateBatch(Actions("u-1")))).Code);
        Assert.Equal("users_not_enabled", (await Assert.ThrowsAsync<CodedForbiddenException>(() => Users(ClientA).ReactivateBatch(Actions("u-1")))).Code);
        Assert.Equal("users_not_enabled", (await Assert.ThrowsAsync<CodedForbiddenException>(() => Users(ClientA).SendInviteBatch(Actions("u-1")))).Code);
    }

    [Fact]
    public async Task StateBatches_ExactlyTheLimit_IsAccepted()
    {
        var result = await Users(ClientA).DeactivateBatch(Actions(Enumerable.Range(0, IntegrationUserActionBatchModel.MaxItems).Select(i => $"u-{i}").ToArray()));

        Assert.Equal(IntegrationUserActionBatchModel.MaxItems, result.Failed);   // all unknown, but the envelope passed and each failed on its own
        Assert.All(result.Items, x => Assert.Equal("user_not_found", x.Error!.Code));
    }

    // ---------- invite and set password ----------

    [Fact]
    public async Task Invite_ResendsWhileThereIsNoPassword_ThenIsRefused()
    {
        await Users(ClientA).Upsert("u-1", Body());

        var sent = await Users(ClientA).SendInvite("u-1");
        Assert.True(sent.InviteSent);
        Assert.Equal(2, _sender.Sent.Count);

        var token = Regex.Match(_sender.Sent.Last().Body, "#token=([^\\s\"<]+)").Groups[1].Value;
        var set = await Passwords().SetPassword(new SetStaffPasswordModel { Token = token, Password = StrongPassword });
        Assert.True(set.Succeeded);

        Assert.True((await Users(ClientA).Get("u-1")).HasPassword);
        var used = await Passwords().SetPassword(new SetStaffPasswordModel { Token = token, Password = StrongPassword });
        Assert.False(used.Succeeded);
        Assert.Equal(StaffActionStateConstants.Used, used.State);
    }

    [Fact]
    public async Task Invite_WithInvitesOff_Is409()
    {
        Configure(ClientA, x => x.SendUserInvites = false);
        await Users(ClientA).Upsert("u-1", Body());

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Users(ClientA).SendInvite("u-1"));
        Assert.Equal("invites_disabled", ex.Code);
    }

    [Fact]
    public async Task SetPassword_WithAGarbageOrWeakPassword_ChangesNothing()
    {
        await Users(ClientA).Upsert("u-1", Body());
        var token = Regex.Match(_sender.Sent.Single().Body, "#token=([^\\s\"<]+)").Groups[1].Value;

        var garbage = await Passwords().Resolve(new ResolveStaffPasswordModel { Token = "garbage" });
        Assert.Equal(StaffActionStateConstants.Invalid, garbage.State);
        var valid = await Passwords().Resolve(new ResolveStaffPasswordModel { Token = token });
        Assert.Equal(StaffActionStateConstants.Valid, valid.State);

        await Assert.ThrowsAnyAsync<Exception>(() => Passwords().SetPassword(new SetStaffPasswordModel { Token = token, Password = "weak" }));
        Assert.False((await Users(ClientA).Get("u-1")).HasPassword);
    }

    // ---------- audit ----------

    [Fact]
    public async Task CreateUpdateAndDeactivate_AreAudited_OnlyOnRealChanges()
    {
        var created = await Users(ClientA).Upsert("u-1", Body());
        await Users(ClientA).Upsert("u-1", Body());                  // no change: no entry
        await Users(ClientA).Upsert("u-1", Body(first: "Samantha"));
        await Users(ClientA).Deactivate("u-1");

        using var context = OpenTenantContext();
        var entries = context.AuditEntry.AsNoTracking()
            .Where(x => x.SubjectType == AuditSubjectTypeConstants.UserAccount && x.SubjectId == created.UserId)
            .OrderBy(x => x.CreatedTimestamp).ToList();
        Assert.Equal(3, entries.Count);
        Assert.Equal(AuditActionConstants.Create, entries[0].Action);
        Assert.All(entries.Skip(1), e => Assert.Equal(AuditActionConstants.Update, e.Action));
        Assert.All(entries, e => Assert.Equal(TokenA, e.ActorApiTokenId));
    }

    // ---------- people on jobs and applications ----------

    [Fact]
    public async Task Job_ExternalRecruiterAndActors_AreResolvedAndEchoed()
    {
        var recruiter = await Users(ClientA).Upsert("rec-1", Body(email: "rec@example.com"));
        var manager = await Users(ClientA).Upsert("hm-1", Body(email: "hm@example.com"));
        var push = Push();
        push.ExternalRecruiterUserId = "rec-1";
        push.ExternalActors = [new IntegrationJobActorModel { ExternalUserId = "hm-1", Role = JobRoleConstants.HiringManager }];

        var job = await Jobs(ClientA).Upsert("4821", push);

        Assert.Equal("rec-1", job.ExternalRecruiterUserId);
        Assert.Equal("hm-1", Assert.Single(job.ExternalActors!).ExternalUserId);
        using var context = OpenTenantContext();
        var row = context.Job.AsNoTracking().Single(x => x.ExternalId == "4821");
        Assert.Equal(recruiter.UserId, row.RecruiterUserId);
        Assert.Contains(context.JobRoleActor.AsNoTracking().Where(x => x.JobId == row.Id), x => x.UserId == manager.UserId && x.JobRole == JobRoleConstants.HiringManager);
    }

    [Fact]
    public async Task Job_UnknownAndForeignAndInactiveUsers_AreRefusedBeforeAnythingIsWritten()
    {
        await Users(ClientB).Upsert("b-user", Body(email: "b@example.com"));
        await Users(ClientA).Upsert("off", Body(email: "off@example.com"));
        await Users(ClientA).Deactivate("off");

        foreach (var (id, code) in new[] { ("nobody", "user_not_found"), ("b-user", "user_not_found"), ("off", "user_inactive") })
        {
            var push = Push();
            push.ExternalRecruiterUserId = id;
            var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Jobs(ClientA).Upsert("4821", push));
            Assert.Equal(code, ex.Code);
        }

        Assert.Equal(0, JobCount());
    }

    [Fact]
    public async Task Job_ActorList_ReconcilesOnlyThisClientsLinkedUsers()
    {
        var native = SeedNative("native@example.com", RecruiterRoleId);
        await Users(ClientA).Upsert("hm-1", Body(email: "hm@example.com"));
        await Users(ClientA).Upsert("hm-2", Body(email: "hm2@example.com"));
        var push = Push();
        push.ExternalActors = [new IntegrationJobActorModel { ExternalUserId = "hm-1", Role = JobRoleConstants.HiringManager }];
        var job = await Jobs(ClientA).Upsert("4821", push);
        var jobId = Row(job.Id).Id;
        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, UserId = native, JobRole = JobRoleConstants.Observer });
            context.SaveChanges();
        }

        push.ExternalActors = [new IntegrationJobActorModel { ExternalUserId = "hm-2", Role = JobRoleConstants.HiringManager }];
        await Jobs(ClientA).Upsert("4821", push);

        using var check = OpenTenantContext();
        var actors = check.JobRoleActor.AsNoTracking().Where(x => x.JobId == jobId).ToList();
        Assert.Contains(actors, x => x.UserId == native);   // a native actor is never removed
        Assert.Single(actors, x => x.JobRole == JobRoleConstants.HiringManager);
    }

    [Fact]
    public async Task Application_ExternalAssignee_IsSetOnCreate_AndNeverChangedByAReplay()
    {
        var first = await Users(ClientA).Upsert("rec-1", Body(email: "rec@example.com"));
        await Users(ClientA).Upsert("rec-2", Body(email: "rec2@example.com"));
        await Jobs(ClientA).Upsert("4821", Push());
        await Candidates(ClientA).Upsert("c-1", new UpsertIntegrationCandidateModel { FirstName = "Dana", LastName = "Reyes", Email = "dana@example.com" });

        var created = await Applications(ClientA).Upsert("a-1", new UpsertIntegrationApplicationModel { CandidateExternalId = "c-1", JobExternalId = "4821", ExternalAssigneeUserId = "rec-1" });
        var replay = await Applications(ClientA).Upsert("a-1", new UpsertIntegrationApplicationModel { CandidateExternalId = "c-1", JobExternalId = "4821", ExternalAssigneeUserId = "rec-2" });

        Assert.Equal("rec-1", created.ExternalAssigneeUserId);
        Assert.Equal("rec-1", replay.ExternalAssigneeUserId);
        using var context = OpenTenantContext();
        Assert.Equal(first.UserId, context.Ticket.AsNoTracking().Single(x => x.Id == created.Id).AssignedToUserId);
    }

    [Fact]
    public async Task Application_UnknownAssignee_IsRefused_AndNothingIsCreated()
    {
        await Jobs(ClientA).Upsert("4821", Push());
        await Candidates(ClientA).Upsert("c-1", new UpsertIntegrationCandidateModel { FirstName = "Dana", LastName = "Reyes", Email = "dana@example.com" });

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Applications(ClientA).Upsert("a-1",
            new UpsertIntegrationApplicationModel { CandidateExternalId = "c-1", JobExternalId = "4821", ExternalAssigneeUserId = "ghost" }));

        Assert.Equal("user_not_found", ex.Code);
        using var context = OpenTenantContext();
        Assert.Empty(context.Ticket);
    }
}
