using Nullref.HireHub.Services.Core.Features.UserAccount.Models;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.UserAccount.Services;

public class UserAccountServiceTests : TestBase
{
    [Fact]
    public async Task Create_MirrorsUserMappingRowInAdminDb_WithSameUserId()
    {
        var service = GetService<UserAccountService>(OpenAdminContext());

        var user = await service.Create(new CreateUserAccountModel
        {
            Email = "recruiter@acme.test",
            FirstName = "Grace",
            LastName = "Hopper",
            Password = "correct-horse-9",
            RoleList = [RecruiterRoleId],
        });

        using var adminContext = OpenAdminContext();
        var mapping = adminContext.UserMapping.Single(x => x.UserId == user.UserId);
        Assert.Equal("recruiter@acme.test", mapping.Email);
        Assert.Equal(TenantId, mapping.TenantId);
    }

    [Fact]
    public async Task Create_RejectsPasswordFailingPolicy()
    {
        var service = GetService<UserAccountService>(OpenAdminContext());

        await Assert.ThrowsAsync<UserAccountValidationException>(() => service.Create(new CreateUserAccountModel
        {
            Email = "weak@acme.test",
            FirstName = "Grace",
            LastName = "Hopper",
            Password = "weak",
            RoleList = [RecruiterRoleId],
        }));
    }

    [Fact]
    public async Task Create_RejectsDuplicateEmail()
    {
        var service = GetService<UserAccountService>(OpenAdminContext());
        var model = new CreateUserAccountModel { Email = "dup@acme.test", FirstName = "A", LastName = "B", Password = "correct-horse-9", RoleList = [RecruiterRoleId] };
        await service.Create(model);

        await Assert.ThrowsAsync<DuplicateUserEmailException>(() => service.Create(model));
    }

    [Fact]
    public async Task GetEffectivePermissions_UnionsPermissionsAcrossRoleList()
    {
        var service = GetService<UserAccountService>(OpenAdminContext());
        var user = await service.Create(new CreateUserAccountModel
        {
            Email = "manager@acme.test",
            FirstName = "Barbara",
            LastName = "Liskov",
            Password = "correct-horse-9",
            RoleList = [AdminRoleId],
        });

        var permissions = await service.GetEffectivePermissions(user.UserId);

        Assert.Equal(Enum.GetValues<PermissionConstants>().ToHashSet(), permissions);
    }

    [Fact]
    public async Task GetEffectivePermissions_BuiltInAdmin_HoldsEveryPermission_EvenIfTheStoredListIsMissingOne()
    {
        // A tenant provisioned before a permission existed has an Admin role that does not list it; the resolver still grants it.
        using (var tenantContext = OpenTenantContext())
        {
            var admin = tenantContext.Role.Single(x => x.Id == AdminRoleId);
            admin.Permissions = admin.Permissions.Where(x => x != PermissionConstants.ViewRates).ToList();
            await tenantContext.SaveChangesAsync();
        }
        var service = GetService<UserAccountService>(OpenAdminContext());
        var user = await service.Create(new CreateUserAccountModel
        {
            Email = "oldadmin@acme.test",
            FirstName = "Old",
            LastName = "Admin",
            Password = "correct-horse-9",
            RoleList = [AdminRoleId],
        });

        var permissions = await service.GetEffectivePermissions(user.UserId);

        Assert.Equal(Enum.GetValues<PermissionConstants>().ToHashSet(), permissions);
    }

    [Fact]
    public async Task GetEffectivePermissions_Recruiter_LacksViewRates()
    {
        var service = GetService<UserAccountService>(OpenAdminContext());
        var user = await service.Create(new CreateUserAccountModel
        {
            Email = "rec@acme.test",
            FirstName = "Rec",
            LastName = "Ruiter",
            Password = "correct-horse-9",
            RoleList = [RecruiterRoleId],
        });

        var permissions = await service.GetEffectivePermissions(user.UserId);

        Assert.DoesNotContain(PermissionConstants.ViewRates, permissions);
    }

    [Fact]
    public async Task GetEffectivePermissions_InactiveUser_ReturnsEmpty()
    {
        var service = GetService<UserAccountService>(OpenAdminContext());
        var user = await service.Create(new CreateUserAccountModel
        {
            Email = "inactive@acme.test",
            FirstName = "A",
            LastName = "B",
            Password = "correct-horse-9",
            RoleList = [AdminRoleId],
        });
        await service.Update(user.UserId, new UpdateUserAccountModel { FirstName = "A", LastName = "B", IsActive = false, RoleList = [AdminRoleId] });

        var permissions = await service.GetEffectivePermissions(user.UserId);

        Assert.Empty(permissions);
    }

    [Fact]
    public async Task Update_ChangesRoleList()
    {
        var service = GetService<UserAccountService>(OpenAdminContext());
        var user = await service.Create(new CreateUserAccountModel
        {
            Email = "reassign@acme.test",
            FirstName = "A",
            LastName = "B",
            Password = "correct-horse-9",
            RoleList = [RecruiterRoleId],
        });

        var updated = await service.Update(user.UserId, new UpdateUserAccountModel { FirstName = "A", LastName = "B", IsActive = true, RoleList = [AdminRoleId] });

        Assert.Equal([AdminRoleId], updated.RoleList);
    }

    [Fact]
    public async Task ListDirectory_ReturnsMinimalShape_OrderedByLastName()
    {
        var service = GetService<UserAccountService>(OpenAdminContext());
        var zed = await service.Create(new CreateUserAccountModel
        {
            Email = "zed@acme.test",
            FirstName = "Ada",
            LastName = "Zeta",
            Password = "correct-horse-9",
            RoleList = [RecruiterRoleId],
        });
        var alpha = await service.Create(new CreateUserAccountModel
        {
            Email = "alpha@acme.test",
            FirstName = "Bob",
            LastName = "Alpha",
            Password = "correct-horse-9",
            RoleList = [RecruiterRoleId],
        });

        var result = await service.ListDirectory();

        var alphaEntry = result.Items.Single(x => x.UserId == alpha.UserId);
        Assert.Equal("Bob", alphaEntry.FirstName);
        Assert.Equal("Alpha", alphaEntry.LastName);
        var zedEntry = result.Items.Single(x => x.UserId == zed.UserId);
        Assert.Equal("Ada", zedEntry.FirstName);
        Assert.Equal("Zeta", zedEntry.LastName);
        Assert.True(result.Items.IndexOf(alphaEntry) < result.Items.IndexOf(zedEntry));
    }

    private async Task<CurrentUserModel> GetCurrentFor(string email, List<Guid> roleList)
    {
        var service = GetService<UserAccountService>(OpenAdminContext());
        var user = await service.Create(new CreateUserAccountModel
        {
            Email = email,
            FirstName = "Test",
            LastName = "User",
            Password = "correct-horse-9",
            RoleList = roleList,
        });
        SignInAs(user.UserId);
        return await service.GetCurrent();
    }

    [Fact]
    public async Task UpdateCurrent_ChangesOnlyTheCallersOwnName_AndTrims()
    {
        var service = GetService<UserAccountService>(OpenAdminContext());
        var me = await service.Create(new CreateUserAccountModel { Email = "me@acme.test", FirstName = "Old", LastName = "Name", Password = "correct-horse-9", RoleList = [RecruiterRoleId] });
        var other = await service.Create(new CreateUserAccountModel { Email = "other@acme.test", FirstName = "Keep", LastName = "Same", Password = "correct-horse-9", RoleList = [RecruiterRoleId] });
        SignInAs(me.UserId);

        var result = await service.UpdateCurrent(new UpdateCurrentUserModel { FirstName = "  Alex ", LastName = " Morgan  " });

        Assert.Equal("Alex", result.FirstName);
        Assert.Equal("Morgan", result.LastName);
        Assert.Equal(me.RoleList, result.RoleList);
        var otherAfter = await service.Get(other.UserId);
        Assert.Equal("Keep", otherAfter.FirstName);
        Assert.Equal("Same", otherAfter.LastName);
    }

    [Fact]
    public async Task TheLandingPage_DefaultsToTheDesk_AndOnlyTheCallersOwnChoiceChanges()
    {
        var service = GetService<UserAccountService>(OpenAdminContext());
        var me = await service.Create(new CreateUserAccountModel { Email = "land@acme.test", FirstName = "Lan", LastName = "Ding", Password = "correct-horse-9", RoleList = [RecruiterRoleId] });
        var other = await service.Create(new CreateUserAccountModel { Email = "land-other@acme.test", FirstName = "Oth", LastName = "Er", Password = "correct-horse-9", RoleList = [RecruiterRoleId] });
        SignInAs(me.UserId);
        Assert.Equal(StaffLandingPageConstants.Desk, (await service.GetCurrent()).LandingPage);

        var kept = await service.UpdateCurrent(new UpdateCurrentUserModel { FirstName = "Lan", LastName = "Ding", LandingPage = StaffLandingPageConstants.Board });

        Assert.Equal(StaffLandingPageConstants.Board, kept.LandingPage);
        SignInAs(other.UserId);
        Assert.Equal(StaffLandingPageConstants.Desk, (await service.GetCurrent()).LandingPage);
    }

    [Fact]
    public async Task UpdateCurrent_WithoutALandingPage_LeavesTheChoiceAsItWas()
    {
        var service = GetService<UserAccountService>(OpenAdminContext());
        var me = await service.Create(new CreateUserAccountModel { Email = "keep-land@acme.test", FirstName = "Old", LastName = "Name", Password = "correct-horse-9", RoleList = [RecruiterRoleId] });
        SignInAs(me.UserId);
        await service.UpdateCurrent(new UpdateCurrentUserModel { FirstName = "Old", LastName = "Name", LandingPage = StaffLandingPageConstants.Board });

        var renamed = await service.UpdateCurrent(new UpdateCurrentUserModel { FirstName = "New", LastName = "Name" });

        Assert.Equal("New", renamed.FirstName);
        Assert.Equal(StaffLandingPageConstants.Board, renamed.LandingPage);
    }

    [Theory]
    [InlineData("", "Morgan")]
    [InlineData("Alex", "   ")]
    public async Task UpdateCurrent_RejectsBlankNames(string first, string last)
    {
        var service = GetService<UserAccountService>(OpenAdminContext());
        var me = await service.Create(new CreateUserAccountModel { Email = "blank@acme.test", FirstName = "Old", LastName = "Name", Password = "correct-horse-9", RoleList = [RecruiterRoleId] });
        SignInAs(me.UserId);

        await Assert.ThrowsAsync<UserAccountValidationException>(() => service.UpdateCurrent(new UpdateCurrentUserModel { FirstName = first, LastName = last }));
    }

    [Fact]
    public async Task GetCurrent_UserWithNoRoles_HasEmptyRolesAndPermissions()
    {
        var me = await GetCurrentFor("norole@acme.test", []);

        Assert.Empty(me.RoleList);
        Assert.Empty(me.Roles);
        Assert.Empty(me.Permissions);
    }

    [Fact]
    public async Task GetCurrent_AdminRole_ReturnsRoleNameAndAllPermissions()
    {
        var me = await GetCurrentFor("admin@acme.test", [AdminRoleId]);

        var role = Assert.Single(me.Roles);
        Assert.Equal(AdminRoleId, role.RoleId);
        Assert.Equal("Admin", role.Name);
        Assert.Equal([AdminRoleId], me.RoleList);
        Assert.Equal(Enum.GetValues<PermissionConstants>().ToHashSet(), me.Permissions.ToHashSet());
    }

    [Fact]
    public async Task GetCurrent_RecruiterRole_ReturnsRecruiterNameAndNoAdminPermissions()
    {
        var me = await GetCurrentFor("recruiter2@acme.test", [RecruiterRoleId]);

        var role = Assert.Single(me.Roles);
        Assert.Equal("Recruiter", role.Name);
        Assert.DoesNotContain(PermissionConstants.ManageUsers, me.Permissions);
        Assert.DoesNotContain(PermissionConstants.ManageRoles, me.Permissions);
        Assert.Contains(PermissionConstants.ViewCandidates, me.Permissions);
    }

    [Fact]
    public async Task GetCurrent_MultipleRoles_ReturnsAllNamesOrdered_AndIgnoresDanglingRoleIds()
    {
        var me = await GetCurrentFor("multi@acme.test", [RecruiterRoleId, AdminRoleId, Guid.NewGuid()]);

        Assert.Equal(["Admin", "Recruiter"], me.Roles.Select(x => x.Name).ToArray());
        Assert.Equal(3, me.RoleList.Count);
    }
}
