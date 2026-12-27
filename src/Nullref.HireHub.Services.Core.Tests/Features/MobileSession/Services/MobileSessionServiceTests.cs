using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Models;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Services;
using Nullref.HireHub.Services.Core.Features.MobileSession.Services;
using Nullref.HireHub.Services.Core.Features.UserAccount.Services;
using Nullref.HireHub.Services.Core.Tests.Features.MobileAuth;

namespace Nullref.HireHub.Services.Core.Tests.Features.MobileSession.Services;

/// <summary>The "signed-in devices" list, removing a device and logging out (MOBILE-APP-PLAN.md section 3.4), as the signed-in recruiter (ambient tenant).</summary>
public class MobileSessionServiceTests : MobileAuthTestBase
{
    private MobileSessionService BuildService(Guid? asUser = null)
    {
        SignInAs(asUser ?? UserId);
        return GetService<MobileSessionService>(new CandidateContextService());
    }

    private async Task<(StaffLoginResponseModel Login, Guid SessionId)> SignInDevice(string deviceId)
    {
        var login = await SignIn(deviceId);
        return (login, SessionOf(login.RefreshToken).Id);
    }

    [Fact]
    public async Task List_ReturnsOneEntryPerLiveDevice_MarksTheCurrentOne_AndHidesRevokedAndExpiredRows()
    {
        var (_, phone) = await SignInDevice("phone");
        var (_, tablet) = await SignInDevice("tablet");
        var (expiredLogin, _) = await SignInDevice("old-phone");
        using (var context = OpenTenantContext())
        {
            context.MobileSession.Single(x => x.DeviceId == "old-phone").ExpiresAt = DateTime.UtcNow.AddMinutes(-5);
            context.SaveChanges();
        }

        var list = await BuildService().List(phone);

        Assert.Equal(2, list.Items.Count);
        Assert.Equal(phone, Assert.Single(list.Items, x => x.IsCurrent).Id);
        Assert.Contains(list.Items, x => x.Id == tablet && !x.IsCurrent);
        Assert.DoesNotContain(list.Items, x => x.DeviceId == "old-phone");
        Assert.NotNull(expiredLogin);
    }

    [Fact]
    public async Task List_AfterARefresh_ShowsTheDeviceOnceWithItsNewestRow()
    {
        var login = await SignIn("phone");
        var refreshed = await BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken });

        var list = await BuildService().List(null);

        var entry = Assert.Single(list.Items);
        Assert.Equal(SessionOf(refreshed.RefreshToken).Id, entry.Id);
        Assert.False(entry.IsCurrent);
        Assert.Equal("phone", entry.DeviceId);
        Assert.Equal("1.0.0", entry.AppVersion);
    }

    [Fact]
    public async Task List_NeverShowsAnotherUsersDevices()
    {
        await SignIn("phone");
        var otherUserId = CreateSecondUser();
        await BuildAuth().StaffLogin(Login(email: "bob@acme.test", password: "another-pass-9", device: Device("bobs-phone")));

        var mine = await BuildService().List(null);
        var bobs = await BuildService(otherUserId).List(null);

        Assert.Equal("phone", Assert.Single(mine.Items).DeviceId);
        Assert.Equal("bobs-phone", Assert.Single(bobs.Items).DeviceId);
    }

    [Fact]
    public async Task List_ForAUserWhoNeverSignedInOnAPhone_IsEmpty()
        => Assert.Empty((await BuildService().List(null)).Items);

    [Fact]
    public async Task Revoke_RevokesTheDeviceChain_SwitchesItsPushOff_AndLeavesOtherDevicesAlone()
    {
        var (phone, phoneId) = await SignInDevice("phone");
        var (tablet, _) = await SignInDevice("tablet");
        AddRegistration("phone", "fcm-phone");

        await BuildService().Revoke(phoneId);

        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.UserRevoked, SessionOf(phone.RefreshToken).RevokedReason);
        Assert.Null(SessionOf(tablet.RefreshToken).RevokedAt);
        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = phone.RefreshToken }));
        using var context = OpenTenantContext();
        Assert.False(context.DeviceRegistration.Single(x => x.DeviceId == "phone").IsActive);
        Assert.Null(context.DeviceRegistration.Single(x => x.DeviceId == "phone").PushToken);
    }

    [Fact]
    public async Task Revoke_WithAStaleLinkOfTheChain_StillRevokesTheDevice()
    {
        var login = await SignIn("phone");
        var staleId = SessionOf(login.RefreshToken).Id;
        var refreshed = await BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken });

        await BuildService().Revoke(staleId);

        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.UserRevoked, SessionOf(refreshed.RefreshToken).RevokedReason);
    }

    [Fact]
    public async Task Revoke_AnotherUsersSessionOrAnUnknownId_IsNotFound_AndChangesNothing()
    {
        var (bobsLogin, bobsSessionId) = await SignInAsSecondUser();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().Revoke(bobsSessionId));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().Revoke(Guid.NewGuid()));

        Assert.Null(SessionOf(bobsLogin.RefreshToken).RevokedAt);
    }

    [Fact]
    public async Task Logout_RevokesTheSession_AsALogout()
    {
        var (login, sessionId) = await SignInDevice("phone");

        await BuildService().Logout(sessionId);

        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.Logout, SessionOf(login.RefreshToken).RevokedReason);
        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken }));
    }

    [Fact]
    public async Task Logout_IsIdempotent_AndIgnoresUnknownAndForeignSessions()
    {
        var (login, sessionId) = await SignInDevice("phone");
        var (bobsLogin, bobsSessionId) = await SignInAsSecondUser();

        await BuildService().Logout(sessionId);
        await BuildService().Logout(sessionId);
        await BuildService().Logout(Guid.NewGuid());
        await BuildService().Logout(bobsSessionId);

        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.Logout, SessionOf(login.RefreshToken).RevokedReason);
        Assert.Null(SessionOf(bobsLogin.RefreshToken).RevokedAt);
    }

    // ---------- arrangement ----------

    private Guid CreateSecondUser()
    {
        using var admin = OpenAdminContext();
        using var tenant = OpenTenantContext();
        var user = TenantUserProvisioning.CreateUser(tenant, admin, TenantId, "bob@acme.test", "Bob", "Roe", "another-pass-9", [RecruiterRoleId]);
        tenant.SaveChanges();
        admin.SaveChanges();
        return user.UserId;
    }

    private async Task<(StaffLoginResponseModel Login, Guid SessionId)> SignInAsSecondUser()
    {
        CreateSecondUser();
        var login = await BuildAuth().StaffLogin(Login(email: "bob@acme.test", password: "another-pass-9", device: Device("bobs-phone")));
        return (login, SessionOf(login.RefreshToken).Id);
    }

    private void AddRegistration(string deviceId, string pushToken)
    {
        using var context = OpenTenantContext();
        var partyId = context.Party.Single(x => x.StaffUserId == UserId).Id;
        context.DeviceRegistration.Add(new TenantEntity.DeviceRegistration
        {
            PartyId = partyId, DeviceId = deviceId, Platform = MobilePlatformConstants.Ios, PushToken = pushToken, AppVersion = "1.0.0", LastSeenAt = DateTime.UtcNow,
        });
        context.SaveChanges();
    }
}
