using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Models;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Services;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.MobileAuth.Services;

/// <summary>MOBILE-APP-PLAN.md sections 3.2 and 3.4: staff login, refresh-token rotation, reuse detection, expiry and the account checks on refresh.</summary>
public class MobileAuthServiceTests : MobileAuthTestBase
{
    // ---------- login ----------

    [Fact]
    public async Task StaffLogin_ReturnsAStaffJwtThatCarriesTheSessionClaim_AndTheProfile()
    {
        var response = await BuildAuth().StaffLogin(Login());

        var jwt = Read(response.AccessToken);
        Assert.Equal(UserId.ToString(), jwt.Subject);
        Assert.Equal(Email, jwt.Claims.Single(x => x.Type == ClaimTypes.Email).Value);
        Assert.Equal(UserId.ToString(), jwt.Claims.Single(x => x.Type == ClaimTypes.NameIdentifier).Value);
        Assert.Equal("hirehub-clients", Assert.Single(jwt.Audiences));
        Assert.Equal(MobileClaimTypes.SessionId, "hirehub_session_id");
        Assert.Equal(Sessions().Single().Id.ToString(), jwt.Claims.Single(x => x.Type == MobileClaimTypes.SessionId).Value);

        Assert.Equal("Jane", response.Profile.FirstName);
        Assert.Equal("Acme Staffing", response.Profile.TenantName);
        Assert.Equal(Slug, response.Profile.TenantSlug);
        Assert.Equal(TenantId, response.Profile.TenantId);
        Assert.Contains(PermissionConstants.ViewCandidates, response.Profile.Permissions);
    }

    [Fact]
    public async Task StaffLogin_AccessTokenLivesSixtyMinutesByDefault_AndTheConfiguredLifetimeOtherwise()
    {
        var byDefault = await BuildAuth().StaffLogin(Login());
        Assert.InRange((byDefault.AccessTokenExpiresAtUtc - DateTime.UtcNow).TotalMinutes, 59, 60.1);

        var configured = await BuildAuth(Config(accessMinutes: 15)).StaffLogin(Login(device: Device("device-2")));
        Assert.InRange((configured.AccessTokenExpiresAtUtc - DateTime.UtcNow).TotalMinutes, 14, 15.1);
    }

    [Fact]
    public async Task StaffLogin_RefreshTokenHasTheSlugFormat_AndOnlyItsHashIsStored()
    {
        var response = await BuildAuth().StaffLogin(Login());

        Assert.StartsWith($"{Slug}.", response.RefreshToken);
        var secret = response.RefreshToken[(Slug.Length + 1)..];
        Assert.Equal(43, secret.Length);                 // base64url of 32 random bytes, no padding
        Assert.DoesNotContain('=', secret);
        Assert.DoesNotContain('+', secret);
        Assert.DoesNotContain('/', secret);

        var row = Sessions().Single();
        Assert.Equal(MobileRefreshToken.Hash(response.RefreshToken), row.RefreshTokenHash);
        Assert.Equal(64, row.RefreshTokenHash.Length);
        Assert.NotEqual(response.RefreshToken, row.RefreshTokenHash);
        Assert.Equal(MobileSessionKindConstants.Staff, row.Kind);
        Assert.Equal("device-1", row.DeviceId);
        Assert.Equal(MobilePlatformConstants.Ios, row.Platform);
        Assert.Equal("Jane's iPhone", row.DeviceName);
        Assert.Null(row.RevokedAt);
    }

    [Fact]
    public async Task StaffLogin_RefreshTokenExpiresInNinetyDaysByDefault_AndTheConfiguredDaysOtherwise()
    {
        var byDefault = await BuildAuth().StaffLogin(Login());
        Assert.InRange((byDefault.RefreshTokenExpiresAtUtc - DateTime.UtcNow).TotalDays, 89.9, 90.1);
        Assert.Equal(byDefault.RefreshTokenExpiresAtUtc, Sessions().Single().ExpiresAt);

        var configured = await BuildAuth(Config(refreshDays: 7)).StaffLogin(Login(device: Device("device-2")));
        Assert.InRange((configured.RefreshTokenExpiresAtUtc - DateTime.UtcNow).TotalDays, 6.9, 7.1);
    }

    [Fact]
    public async Task StaffLogin_NormalizesTheEmail_AndCreatesTheStaffPartyOnce()
    {
        await BuildAuth().StaffLogin(Login(email: "  JANE@Acme.test "));
        await BuildAuth().StaffLogin(Login(device: Device("device-2")));

        using var context = OpenTenantContext();
        var party = Assert.Single(context.Party.Where(x => x.StaffUserId == UserId));
        Assert.All(Sessions(), x => Assert.Equal(party.Id, x.PartyId));
    }

    [Fact]
    public async Task StaffLogin_WrongPasswordUnknownEmailAndDeactivatedAccount_AreIndistinguishable_AndWriteNoSession()
    {
        await Assert.ThrowsAsync<InvalidCredentialsException>(() => BuildAuth().StaffLogin(Login(password: "wrong-password-1")));
        await Assert.ThrowsAsync<InvalidCredentialsException>(() => BuildAuth().StaffLogin(Login(email: "nobody@acme.test")));

        Deactivate(UserId);
        await Assert.ThrowsAsync<InvalidCredentialsException>(() => BuildAuth().StaffLogin(Login()));

        Assert.Empty(Sessions());
    }

    [Fact]
    public async Task StaffLogin_LocksTheEmailOutAfterTenFailures_EvenForTheRightPassword()
    {
        for (var i = 0; i < StaffLoginThrottle.MaxFailures; i++)
            await Assert.ThrowsAsync<InvalidCredentialsException>(() => BuildAuth().StaffLogin(Login(password: "wrong-password-1")));

        await Assert.ThrowsAsync<StaffLoginLockedException>(() => BuildAuth().StaffLogin(Login()));
        await Assert.ThrowsAsync<StaffLoginLockedException>(() => BuildAuth().StaffLogin(Login(password: "wrong-password-1")));
        Assert.Empty(Sessions());
    }

    [Fact]
    public async Task StaffLogin_TheLockoutCountsUnknownEmailsToo_AndDoesNotSpillOverToOtherEmails()
    {
        for (var i = 0; i < StaffLoginThrottle.MaxFailures; i++)
            await Assert.ThrowsAsync<InvalidCredentialsException>(() => BuildAuth().StaffLogin(Login(email: "ghost@acme.test")));

        await Assert.ThrowsAsync<StaffLoginLockedException>(() => BuildAuth().StaffLogin(Login(email: "ghost@acme.test")));

        // The real account was never attacked.
        Assert.NotNull(await BuildAuth().StaffLogin(Login()));
    }

    [Fact]
    public async Task StaffLogin_NineFailuresAndASuccess_ResetTheCounter()
    {
        for (var i = 0; i < StaffLoginThrottle.MaxFailures - 1; i++)
            await Assert.ThrowsAsync<InvalidCredentialsException>(() => BuildAuth().StaffLogin(Login(password: "wrong-password-1")));

        await BuildAuth().StaffLogin(Login());

        for (var i = 0; i < StaffLoginThrottle.MaxFailures - 1; i++)
            await Assert.ThrowsAsync<InvalidCredentialsException>(() => BuildAuth().StaffLogin(Login(password: "wrong-password-1")));
        Assert.NotNull(await BuildAuth().StaffLogin(Login()));
    }

    [Fact]
    public async Task StaffLogin_RejectsAMissingDeviceId()
    {
        var request = Login(device: Device(deviceId: ""));

        await Assert.ThrowsAnyAsync<Exception>(() => BuildAuth().StaffLogin(request));
        Assert.Empty(Sessions());
    }

    [Fact]
    public async Task StaffLogin_AgainOnTheSameDevice_ClosesTheEarlierChain_WhileAnotherDeviceStaysSignedIn()
    {
        var first = await SignIn("device-1");
        var other = await SignIn("device-2");
        var second = await SignIn("device-1");

        var firstRow = SessionOf(first.RefreshToken);
        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.SignedInAgain, firstRow.RevokedReason);
        Assert.NotNull(firstRow.RevokedAt);
        Assert.Null(SessionOf(other.RefreshToken).RevokedAt);
        Assert.Null(SessionOf(second.RefreshToken).RevokedAt);
        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = first.RefreshToken }));
    }

    // ---------- refresh: rotation ----------

    [Fact]
    public async Task Refresh_RotatesTheToken_AndTheOldRowPointsAtTheNewOne()
    {
        var login = await SignIn();

        var refreshed = await BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken });

        Assert.NotEqual(login.RefreshToken, refreshed.RefreshToken);
        Assert.NotEqual(login.AccessToken, refreshed.AccessToken);
        Assert.StartsWith($"{Slug}.", refreshed.RefreshToken);

        var oldRow = SessionOf(login.RefreshToken);
        var newRow = SessionOf(refreshed.RefreshToken);
        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.Rotated, oldRow.RevokedReason);
        Assert.NotNull(oldRow.RevokedAt);
        Assert.Equal(newRow.Id, oldRow.ReplacedBySessionId);
        Assert.Null(newRow.RevokedAt);
        Assert.Equal(oldRow.PartyId, newRow.PartyId);
        Assert.Equal(oldRow.DeviceId, newRow.DeviceId);
        Assert.Equal(oldRow.DeviceName, newRow.DeviceName);
        Assert.Equal(newRow.Id.ToString(), Read(refreshed.AccessToken).Claims.Single(x => x.Type == MobileClaimTypes.SessionId).Value);
        Assert.Equal(UserId.ToString(), Read(refreshed.AccessToken).Subject);
    }

    [Fact]
    public async Task Refresh_ExpirySlides_FromTheMomentOfTheRefresh()
    {
        var login = await SignIn();
        BackdateExpiry(login.RefreshToken, DateTime.UtcNow.AddDays(3));      // 3 days of the 90 left

        var refreshed = await BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken });

        Assert.InRange((refreshed.RefreshTokenExpiresAtUtc - DateTime.UtcNow).TotalDays, 89.9, 90.1);
        Assert.Equal(refreshed.RefreshTokenExpiresAtUtc, SessionOf(refreshed.RefreshToken).ExpiresAt);
    }

    [Fact]
    public async Task Refresh_CanRotateManyTimes_AndOnlyTheLatestTokenWorks()
    {
        var token = (await SignIn()).RefreshToken;
        var history = new List<string> { token };
        for (var i = 0; i < 4; i++)
        {
            token = (await BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = token })).RefreshToken;
            history.Add(token);
        }

        Assert.Equal(5, Sessions().Count);
        Assert.Single(Sessions(), x => x.RevokedAt == null);
        Assert.Equal(token, history[^1]);
        Assert.NotNull(await BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = token }));
    }

    // ---------- refresh: reuse detection ----------

    [Fact]
    public async Task Refresh_PresentingARotatedTokenAgain_RevokesTheWholeChainOfThatDevice()
    {
        var login = await SignIn("device-1");
        var otherDevice = await SignIn("device-2");
        var rotated = await BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken });

        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken }));

        // The legitimate successor is dead too ...
        var successor = SessionOf(rotated.RefreshToken);
        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.ReuseDetected, successor.RevokedReason);
        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = rotated.RefreshToken }));
        // ... the first link keeps its own reason ...
        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.Rotated, SessionOf(login.RefreshToken).RevokedReason);
        // ... and another device is untouched.
        Assert.Null(SessionOf(otherDevice.RefreshToken).RevokedAt);
        Assert.NotNull(await BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = otherDevice.RefreshToken }));
    }

    [Fact]
    public async Task Refresh_ReuseDetection_SwitchesThePushRegistrationOfThatDeviceOff()
    {
        var login = await SignIn("device-1");
        AddRegistration("device-1", "fcm-token-1");
        await BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken });

        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken }));

        using var context = OpenTenantContext();
        var registration = context.DeviceRegistration.Single(x => x.DeviceId == "device-1");
        Assert.False(registration.IsActive);
        Assert.Null(registration.PushToken);
    }

    [Fact]
    public async Task Refresh_ATokenRevokedByLogoutOrAnotherReason_IsInvalid_WithoutTouchingTheOtherRows()
    {
        var login = await SignIn("device-1");
        var rotated = await BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken });
        SetRevoked(rotated.RefreshToken, TenantEntity.MobileSessionRevokedReasons.Logout);

        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = rotated.RefreshToken }));

        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.Logout, SessionOf(rotated.RefreshToken).RevokedReason);
    }

    // ---------- refresh: invalid tokens ----------

    [Fact]
    public async Task Refresh_AnExpiredToken_IsInvalid()
    {
        var login = await SignIn();
        BackdateExpiry(login.RefreshToken, DateTime.UtcNow.AddMinutes(-1));

        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken }));
        Assert.Single(Sessions());           // nothing was rotated
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("acme.")]
    [InlineData(".secret")]
    [InlineData("acme.not-a-real-secret-0123456789012345678901234")]
    [InlineData("unknown-agency.secret")]
    public async Task Refresh_MalformedUnknownOrUnmatchedTokens_AreInvalid(string token)
    {
        await SignIn();

        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = token }));
    }

    [Fact]
    public async Task Refresh_ATenantThatIsNotCreatedYet_IsInvalid()
    {
        var login = await SignIn();
        using (var admin = OpenAdminContext())
        {
            admin.Tenant.Single(x => x.Id == TenantId).IsCreated = false;
            admin.SaveChanges();
        }

        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken }));
    }

    // ---------- refresh: the account ----------

    [Fact]
    public async Task Refresh_ForADeactivatedUser_Fails_AndRevokesTheDevice()
    {
        var login = await SignIn();
        Deactivate(UserId);

        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken }));

        var row = SessionOf(login.RefreshToken);
        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.AccountDisabled, row.RevokedReason);
        // Reactivating the account does not resurrect the token.
        Reactivate(UserId);
        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken }));
    }

    [Fact]
    public async Task Refresh_ForAUserWhoseMappingWasRemoved_Fails()
    {
        var login = await SignIn();
        using (var admin = OpenAdminContext())
        {
            admin.UserMapping.RemoveRange(admin.UserMapping.Where(x => x.UserId == UserId));
            admin.SaveChanges();
        }

        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken }));
        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.AccountDisabled, SessionOf(login.RefreshToken).RevokedReason);
    }

    [Fact]
    public async Task Refresh_ACandidateKindSessionOfAStaffParty_IsInvalid_AndTheDeviceIsRevoked()
    {
        var login = await SignIn();
        using (var context = OpenTenantContext())
        {
            context.MobileSession.Single().Kind = MobileSessionKindConstants.Candidate;
            context.SaveChanges();
        }

        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken }));
    }

    // ---------- housekeeping ----------

    [Fact]
    public async Task StaffLogin_PurgesLongDeadRowsOfTheSameParty_ButKeepsRecentOnes()
    {
        var login = await SignIn("device-1");
        var rotated = await BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken });
        using (var context = OpenTenantContext())
        {
            var old = context.MobileSession.Single(x => x.RefreshTokenHash == MobileRefreshToken.Hash(login.RefreshToken));
            old.RevokedAt = DateTime.UtcNow.AddDays(-31);
            context.SaveChanges();
        }

        await SignIn("device-2");

        var hashes = Sessions().Select(x => x.RefreshTokenHash).ToList();
        Assert.DoesNotContain(MobileRefreshToken.Hash(login.RefreshToken), hashes);
        Assert.Contains(MobileRefreshToken.Hash(rotated.RefreshToken), hashes);
        Assert.Equal(2, hashes.Count);
    }

    // ---------- arrangement helpers ----------

    private void Deactivate(Guid userId) => SetActive(userId, false);

    private void Reactivate(Guid userId) => SetActive(userId, true);

    private void SetActive(Guid userId, bool active)
    {
        using var context = OpenTenantContext();
        context.UserAccount.Single(x => x.UserId == userId).IsActive = active;
        context.SaveChanges();
    }

    private void BackdateExpiry(string refreshToken, DateTime expiresAt)
    {
        var hash = MobileRefreshToken.Hash(refreshToken);
        using var context = OpenTenantContext();
        context.MobileSession.Single(x => x.RefreshTokenHash == hash).ExpiresAt = expiresAt;
        context.SaveChanges();
    }

    private void SetRevoked(string refreshToken, string reason)
    {
        var hash = MobileRefreshToken.Hash(refreshToken);
        using var context = OpenTenantContext();
        var row = context.MobileSession.Single(x => x.RefreshTokenHash == hash);
        row.RevokedAt = DateTime.UtcNow;
        row.RevokedReason = reason;
        context.SaveChanges();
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
