using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.Device.Models;
using Nullref.HireHub.Services.Core.Features.Device.Services;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using Nullref.HireHub.Services.Core.Tests.Features.MobileAuth;

namespace Nullref.HireHub.Services.Core.Tests.Features.Device.Services;

/// <summary>PUT devices/current: the push registration of the signed-in recruiter's device (MOBILE-APP-PLAN.md section 7.1).</summary>
public class DeviceServiceTests : MobileAuthTestBase
{
    private DeviceService BuildService(Guid? asUser = null)
    {
        SignInAs(asUser ?? UserId);
        return GetService<DeviceService>(new CandidateContextService());
    }

    private static UpsertDeviceModel Model(string deviceId = "phone", string? token = "fcm-1", string version = "1.0.0")
        => new() { DeviceId = deviceId, Platform = MobilePlatformConstants.Android, PushToken = token, AppVersion = version, Locale = "en-US", TimeZone = "America/Chicago" };

    [Fact]
    public async Task UpsertCurrent_CreatesTheRegistration_AndNeverEchoesTheToken()
    {
        var saved = await BuildService().UpsertCurrent(Model());

        Assert.True(saved.HasPushToken);
        Assert.True(saved.IsActive);
        Assert.Equal("America/Chicago", saved.TimeZone);

        using var context = OpenTenantContext();
        var row = Assert.Single(context.DeviceRegistration);
        Assert.Equal("fcm-1", row.PushToken);
        Assert.Equal(context.Party.Single(x => x.StaffUserId == UserId).Id, row.PartyId);
        Assert.Equal(MobilePlatformConstants.Android, row.Platform);
    }

    [Fact]
    public async Task UpsertCurrent_Again_UpdatesTheSameRow()
    {
        await BuildService().UpsertCurrent(Model(token: "fcm-1", version: "1.0.0"));

        await BuildService().UpsertCurrent(Model(token: "fcm-2", version: "1.1.0"));

        using var context = OpenTenantContext();
        var row = Assert.Single(context.DeviceRegistration);
        Assert.Equal("fcm-2", row.PushToken);
        Assert.Equal("1.1.0", row.AppVersion);
    }

    [Fact]
    public async Task UpsertCurrent_WithoutAToken_ClearsTheSavedOne_AndReactivatesADeactivatedRegistration()
    {
        await BuildService().UpsertCurrent(Model(token: "fcm-1"));
        using (var context = OpenTenantContext())
        {
            context.DeviceRegistration.Single().IsActive = false;
            context.SaveChanges();
        }

        var saved = await BuildService().UpsertCurrent(Model(token: "  "));

        Assert.False(saved.HasPushToken);
        Assert.True(saved.IsActive);
        using var verify = OpenTenantContext();
        Assert.Null(verify.DeviceRegistration.Single().PushToken);
    }

    [Fact]
    public async Task UpsertCurrent_TakesAPushTokenAwayFromAnotherRegistration_SoAPhoneOnlyPushesToItsLastUser()
    {
        await BuildService().UpsertCurrent(Model(deviceId: "phone", token: "shared-token"));
        var bob = CreateSecondUser();

        await BuildService(bob).UpsertCurrent(Model(deviceId: "phone", token: "shared-token"));

        using var context = OpenTenantContext();
        Assert.Equal(2, context.DeviceRegistration.Count());
        var bobsParty = context.Party.Single(x => x.StaffUserId == bob).Id;
        var mine = context.DeviceRegistration.Single(x => x.PartyId != bobsParty);
        Assert.Null(mine.PushToken);
        Assert.False(mine.IsActive);
        Assert.Equal("shared-token", context.DeviceRegistration.Single(x => x.PartyId == bobsParty).PushToken);
    }

    [Fact]
    public async Task UpsertCurrent_TheSameDeviceIdForTwoUsers_AreTwoRegistrations()
    {
        await BuildService().UpsertCurrent(Model(deviceId: "phone", token: "a"));
        await BuildService(CreateSecondUser()).UpsertCurrent(Model(deviceId: "phone", token: "b"));

        using var context = OpenTenantContext();
        Assert.Equal(2, context.DeviceRegistration.Count());
    }

    [Fact]
    public async Task UpsertCurrent_RejectsAMissingDeviceIdOrAppVersion()
    {
        await Assert.ThrowsAnyAsync<Exception>(() => BuildService().UpsertCurrent(Model(deviceId: "")));
        await Assert.ThrowsAnyAsync<Exception>(() => BuildService().UpsertCurrent(Model(version: "")));

        using var context = OpenTenantContext();
        Assert.Empty(context.DeviceRegistration);
    }

    private Guid CreateSecondUser()
    {
        using var admin = OpenAdminContext();
        using var tenant = OpenTenantContext();
        var user = TenantUserProvisioning.CreateUser(tenant, admin, TenantId, "bob@acme.test", "Bob", "Roe", "another-pass-9", [RecruiterRoleId]);
        tenant.SaveChanges();
        admin.SaveChanges();
        return user.UserId;
    }
}
