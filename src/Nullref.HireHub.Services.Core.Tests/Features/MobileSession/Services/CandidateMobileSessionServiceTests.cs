using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.Device.Models;
using Nullref.HireHub.Services.Core.Features.Device.Services;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Models;
using Nullref.HireHub.Services.Core.Features.MobileSession.Services;
using Nullref.HireHub.Services.Core.Tests.Features.MobileAuth;

namespace Nullref.HireHub.Services.Core.Tests.Features.MobileSession.Services;

/// <summary>The candidate branches of the shared session and device services (MOBILE-APP-PLAN.md sections 3.4 and 7.5): the caller is the candidate the
/// candidate context middleware stamped, so a candidate only ever sees and changes their own devices, and never a recruiter's.</summary>
public class CandidateMobileSessionServiceTests : CandidateMobileAuthTestBase
{
    private static CandidateContextService As(string email, Guid tenantId) => new() { Email = email, TenantId = tenantId, Slug = Slug };

    private MobileSessionService Sessions(string email = CandidateEmail) => GetService<MobileSessionService>(As(email, TenantId));

    private DeviceService Devices(string email = CandidateEmail) => GetService<DeviceService>(As(email, TenantId));

    private async Task<(CandidateLoginResponseModel Login, Guid SessionId)> SignInCandidateDevice(string email, string deviceId)
    {
        var (code, _, _) = await IssueMobileEmail(email, addCandidate: !CandidateExists(email));
        var login = await BuildCandidateAuth().VerifyCode(CodeBody(code, email, deviceId: deviceId));
        return (login, SessionOf(login.RefreshToken).Id);
    }

    private bool CandidateExists(string email)
    {
        using var context = OpenTenantContext();
        return context.Candidate.Any(x => x.Email == email);
    }

    [Fact]
    public async Task List_ShowsOnlyTheCandidatesOwnLiveDevices_AndMarksTheCurrentOne()
    {
        var (_, phone) = await SignInCandidateDevice(CandidateEmail, "phone");
        var (_, tablet) = await SignInCandidateDevice(CandidateEmail, "tablet");
        await SignInCandidateDevice("other@example.com", "other-phone");
        await SignIn("recruiter-phone");   // a staff session of the same tenant

        var list = await Sessions().List(phone);

        Assert.Equal(2, list.Items.Count);
        Assert.Equal(["phone", "tablet"], list.Items.Select(x => x.DeviceId).Order());
        Assert.Equal(phone, Assert.Single(list.Items, x => x.IsCurrent).Id);
        Assert.Contains(list.Items, x => x.Id == tablet);
    }

    [Fact]
    public async Task Revoke_EndsOneOfTheCandidatesDevices_AndSwitchesItsPushOff()
    {
        var (login, phone) = await SignInCandidateDevice(CandidateEmail, "phone");
        await Devices().UpsertCurrent(new UpsertDeviceModel { DeviceId = "phone", Platform = MobilePlatformConstants.Ios, PushToken = "fcm-9", AppVersion = "1.0.0" });

        await Sessions().Revoke(phone);

        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.UserRevoked, SessionOf(login.RefreshToken).RevokedReason);
        using var context = OpenTenantContext();
        var registration = Assert.Single(context.DeviceRegistration);
        Assert.False(registration.IsActive);
        Assert.Null(registration.PushToken);
    }

    [Fact]
    public async Task Revoke_AnotherCandidatesOrARecruitersSession_IsNotFound()
    {
        var (other, otherSession) = await SignInCandidateDevice("other@example.com", "other-phone");
        await SignInCandidateDevice(CandidateEmail, "phone");
        var staff = await SignIn("recruiter-phone");

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Sessions().Revoke(otherSession));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Sessions().Revoke(SessionOf(staff.RefreshToken).Id));

        Assert.Null(SessionOf(other.RefreshToken).RevokedAt);
        Assert.Null(SessionOf(staff.RefreshToken).RevokedAt);
    }

    [Fact]
    public async Task Logout_EndsTheCandidatesSession_AndIsIdempotent()
    {
        var (login, phone) = await SignInCandidateDevice(CandidateEmail, "phone");

        await Sessions().Logout(phone);
        await Sessions().Logout(phone);
        await Sessions().Logout(Guid.NewGuid());

        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.Logout, SessionOf(login.RefreshToken).RevokedReason);
    }

    [Fact]
    public async Task Upsert_RegistersTheDeviceOnTheCandidatesParty()
    {
        var (login, _) = await SignInCandidateDevice(CandidateEmail, "phone");

        var saved = await Devices().UpsertCurrent(new UpsertDeviceModel { DeviceId = "phone", Platform = MobilePlatformConstants.Ios, PushToken = "fcm-1", AppVersion = "1.0.0" });

        Assert.True(saved.HasPushToken);
        using var context = OpenTenantContext();
        var registration = Assert.Single(context.DeviceRegistration);
        Assert.Equal(SessionOf(login.RefreshToken).PartyId, registration.PartyId);
        Assert.Equal(CandidateEmail, context.Party.Single(x => x.Id == registration.PartyId).CandidateEmail);
    }

    [Fact]
    public async Task Upsert_ACandidateWithNoPartyYet_GetsOne()
    {
        await Devices("fresh@example.com").UpsertCurrent(new UpsertDeviceModel { DeviceId = "phone", Platform = MobilePlatformConstants.Android, AppVersion = "1.0.0" });

        using var context = OpenTenantContext();
        Assert.Single(context.Party.Where(x => x.CandidateEmail == "fresh@example.com"));
    }
}
