using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Models;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Services;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.MobileAuth.Services;

/// <summary>The candidate half of mobile sign-in (MOBILE-APP-PLAN.md sections 3.3, 3.4 and 8): code and link redemption, attempt limit, expiry, single use,
/// the review-demo path, agency search, request-link queueing and the candidate branch of refresh.</summary>
public class CandidateMobileAuthServiceTests : CandidateMobileAuthTestBase
{
    // ---------- the email ----------

    [Fact]
    public async Task Send_MobileChannel_EmailsTheLinkAndASixDigitCode_AndStoresOnlyHashes()
    {
        var (code, token, rowId) = await IssueMobileEmail();

        var body = EmailSender.Sent.Single().Body;
        Assert.Contains($"{BaseUrl}/careers/{Slug}/my/verify#token={token}", body);
        Assert.Matches("^[0-9]{6}$", code);
        Assert.Contains("15 minutes", body);

        var row = Assert.Single(Tokens());
        Assert.Equal(rowId, row.Id);
        Assert.Equal(CandidateLoginChannelConstants.Mobile, row.Channel);
        Assert.Equal(0, row.FailedAttempts);
        Assert.NotNull(row.CodeHash);
        Assert.Equal(64, row.CodeHash!.Length);
        Assert.NotEqual(code, row.CodeHash);
        Assert.Equal(CandidateLoginCode.Hash(rowId, code), row.CodeHash);
        Assert.InRange(row.ExpiresAt, DateTime.UtcNow.AddMinutes(14), DateTime.UtcNow.AddMinutes(16));
    }

    [Fact]
    public async Task Send_WebChannel_StaysLinkOnly_WithNoCode()
    {
        AddCandidate();

        await BuildSender().Send(CandidateEmail, null);

        var body = EmailSender.Sent.Single().Body;
        Assert.DoesNotMatch("(?m)^[0-9]{6}\\r?$", body);
        var row = Assert.Single(Tokens());
        Assert.Equal(CandidateLoginChannelConstants.Web, row.Channel);
        Assert.Null(row.CodeHash);
    }

    [Fact]
    public async Task Send_WebAndMobileRequestsShareTheThreePerWindowThrottle()
    {
        AddCandidate();

        await BuildSender().Send(CandidateEmail, null);
        await BuildSender().Send(CandidateEmail, null, CandidateLoginChannelConstants.Mobile);
        await BuildSender().Send(CandidateEmail, null, CandidateLoginChannelConstants.Mobile);
        await BuildSender().Send(CandidateEmail, null, CandidateLoginChannelConstants.Mobile);

        Assert.Equal(3, EmailSender.Sent.Count);
        Assert.Equal(3, Tokens().Count);
    }

    // ---------- verify-code ----------

    [Fact]
    public async Task VerifyCode_SignsTheCandidateIn_WithTokensAndACandidateSession()
    {
        var (code, _, _) = await IssueMobileEmail();

        var result = await BuildCandidateAuth().VerifyCode(CodeBody(code));

        Assert.Equal(Slug, result.TenantSlug);
        Assert.Equal("Acme Staffing", result.TenantName);
        Assert.Equal(CandidateEmail, result.Email);
        Assert.StartsWith($"{Slug}.", result.RefreshToken);
        Assert.True(result.RefreshTokenExpiresAtUtc > DateTime.UtcNow.AddDays(89));
        Assert.InRange(result.AccessTokenExpiresAtUtc, DateTime.UtcNow.AddMinutes(59), DateTime.UtcNow.AddMinutes(61));

        var jwt = Read(result.AccessToken);
        Assert.Contains("hirehub-candidate", jwt.Audiences);
        Assert.Equal(CandidateEmail, jwt.Claims.Single(x => x.Type == CandidateClaimTypes.Email).Value);
        Assert.Equal(TenantId.ToString(), jwt.Claims.Single(x => x.Type == CandidateClaimTypes.Tenant).Value);

        var session = SessionOf(result.RefreshToken);
        Assert.Equal(MobileSessionKindConstants.Candidate, session.Kind);
        Assert.Equal("phone-1", session.DeviceId);
        Assert.Equal(session.Id.ToString(), jwt.Claims.Single(x => x.Type == MobileClaimTypes.SessionId).Value);
        using var context = OpenTenantContext();
        Assert.Equal(CandidateEmail, context.Party.Single(x => x.Id == session.PartyId).CandidateEmail);
    }

    [Fact]
    public async Task VerifyCode_IsSingleUse_AndTheLinkOfTheSameEmailDiesWithIt()
    {
        var (code, token, _) = await IssueMobileEmail();
        await BuildCandidateAuth().VerifyCode(CodeBody(code));

        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().VerifyCode(CodeBody(code, deviceId: "phone-2")));
        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().Verify(LinkBody(token, deviceId: "phone-2")));
        Assert.NotNull(Assert.Single(Tokens()).ConsumedAt);
    }

    [Fact]
    public async Task VerifyCode_TrimsAndLowercasesTheEmail_AndTheCode()
    {
        var (code, _, _) = await IssueMobileEmail();

        var result = await BuildCandidateAuth().VerifyCode(CodeBody($" {code} ", $"  {CandidateEmail.ToUpperInvariant()} ", $" {Slug.ToUpperInvariant()} "));

        Assert.Equal(CandidateEmail, result.Email);
    }

    [Fact]
    public async Task VerifyCode_AWrongCode_IsRejected_AndCountsAnAttempt()
    {
        var (code, _, _) = await IssueMobileEmail();

        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().VerifyCode(CodeBody(WrongCode(code))));

        var row = Assert.Single(Tokens());
        Assert.Equal(1, row.FailedAttempts);
        Assert.Null(row.ConsumedAt);
        Assert.Empty(Sessions());

        // The right code still works while attempts remain.
        await BuildCandidateAuth().VerifyCode(CodeBody(code));
    }

    [Fact]
    public async Task VerifyCode_FiveWrongAttempts_BurnTheTokenSoEvenTheRightCodeAndTheLinkFail()
    {
        var (code, token, _) = await IssueMobileEmail();

        for (var i = 0; i < 5; i++)
            await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().VerifyCode(CodeBody(WrongCode(code))));

        var row = Assert.Single(Tokens());
        Assert.Equal(5, row.FailedAttempts);
        Assert.NotNull(row.ConsumedAt);

        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().VerifyCode(CodeBody(code)));
        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().Verify(LinkBody(token)));
        Assert.Empty(Sessions());
        Assert.Equal(5, Assert.Single(Tokens()).FailedAttempts);   // the burned row is not counted further
    }

    [Fact]
    public async Task VerifyCode_AFourthWrongAttempt_LeavesTheRightCodeUsable()
    {
        var (code, _, _) = await IssueMobileEmail();

        for (var i = 0; i < 4; i++)
            await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().VerifyCode(CodeBody(WrongCode(code))));

        var result = await BuildCandidateAuth().VerifyCode(CodeBody(code));
        Assert.Equal(CandidateEmail, result.Email);
    }

    [Fact]
    public async Task VerifyCode_AnExpiredCode_IsRejected()
    {
        var (code, _, rowId) = await IssueMobileEmail();
        using (var context = OpenTenantContext())
        {
            context.CandidateLoginToken.Single(x => x.Id == rowId).ExpiresAt = DateTime.UtcNow.AddSeconds(-1);
            context.SaveChanges();
        }

        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().VerifyCode(CodeBody(code)));
        Assert.Empty(Sessions());
    }

    [Fact]
    public async Task VerifyCode_TheCodeOfAnotherEmailOrAnotherTenant_IsRejected()
    {
        var (code, _, _) = await IssueMobileEmail();
        AddCandidate("other@example.com");

        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().VerifyCode(CodeBody(code, "other@example.com")));
        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().VerifyCode(CodeBody(code, slug: "no-such-agency")));
        Assert.Empty(Sessions());
    }

    [Fact]
    public async Task VerifyCode_AMalformedCode_IsRejectedWithoutCountingAnAttempt()
    {
        await IssueMobileEmail();

        foreach (var bad in new[] { "12345", "1234567", "12a456", "      ", "١٢٣٤٥٦" })
            await Assert.ThrowsAnyAsync<Exception>(() => BuildCandidateAuth().VerifyCode(CodeBody(bad)));

        Assert.Equal(0, Assert.Single(Tokens()).FailedAttempts);
    }

    [Fact]
    public async Task VerifyCode_AWebChannelRowHasNoCode_SoNothingMatches()
    {
        AddCandidate();
        await BuildSender().Send(CandidateEmail, null);   // web: no code

        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().VerifyCode(CodeBody("123456")));

        Assert.Equal(0, Assert.Single(Tokens()).FailedAttempts);
    }

    [Fact]
    public async Task VerifyCode_WithTwoOutstandingEmails_EitherCodeWorks_AndAWrongGuessIsChargedToBoth()
    {
        var (first, _, _) = await IssueMobileEmail();
        var (second, _, _) = await IssueMobileEmail(addCandidate: false);
        var wrong = first != "000000" && second != "000000" ? "000000" : "999999";

        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().VerifyCode(CodeBody(wrong)));
        Assert.All(Tokens(), x => Assert.Equal(1, x.FailedAttempts));

        await BuildCandidateAuth().VerifyCode(CodeBody(first));
        Assert.Single(Tokens(), x => x.ConsumedAt != null);
    }

    // ---------- verify (link) ----------

    [Fact]
    public async Task Verify_TheLinkToken_SignsIn_AndBurnsTheCodeToo()
    {
        var (code, token, _) = await IssueMobileEmail();

        var result = await BuildCandidateAuth().Verify(LinkBody(token));

        Assert.Equal(CandidateEmail, result.Email);
        Assert.Equal(MobileSessionKindConstants.Candidate, SessionOf(result.RefreshToken).Kind);
        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().Verify(LinkBody(token, deviceId: "phone-2")));
        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().VerifyCode(CodeBody(code, deviceId: "phone-2")));
    }

    [Fact]
    public async Task Verify_AWebLinkWorksInTheApp_AndGarbageOrAnotherTenantsTokenDoesNot()
    {
        AddCandidate();
        await BuildSender().Send(CandidateEmail, null);
        var body = EmailSender.Sent.Single().Body;
        var start = body.IndexOf("#token=", StringComparison.Ordinal) + "#token=".Length;
        var token = body[start..body.IndexOfAny(['\r', '\n', ' '], start)];

        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().Verify(LinkBody("garbage-token")));
        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth().Verify(LinkBody(token, slug: "no-such-agency")));

        Assert.Equal(CandidateEmail, (await BuildCandidateAuth().Verify(LinkBody(token))).Email);
    }

    [Fact]
    public async Task SigningInAgainOnTheSameDevice_ClosesTheEarlierChain_AndKeepsOnePartyPerCandidate()
    {
        var (first, _, _) = await IssueMobileEmail();
        var one = await BuildCandidateAuth().VerifyCode(CodeBody(first));
        var (second, _, _) = await IssueMobileEmail(addCandidate: false);
        var two = await BuildCandidateAuth().VerifyCode(CodeBody(second));

        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.SignedInAgain, SessionOf(one.RefreshToken).RevokedReason);
        Assert.Null(SessionOf(two.RefreshToken).RevokedAt);
        using var context = OpenTenantContext();
        Assert.Single(context.Party.Where(x => x.CandidateEmail == CandidateEmail));
    }

    // ---------- review demo ----------

    private Dictionary<string, string?> Review(string enabled = "true", string slug = Slug, string email = "review@example.com", string? code = "424242")
        => new()
        {
            ["DemoSite:CandidateLinksEnabled"] = enabled,
            ["DemoSite:CandidateReviewTenantSlug"] = slug,
            ["DemoSite:CandidateReviewEmail"] = email,
            ["DemoSite:CandidateReviewCode"] = code,
        };

    [Fact]
    public async Task ReviewCode_OnTheDemoTenant_SignsTheReviewAddressInWithoutAnEmail()
    {
        var result = await BuildCandidateAuth(CandidateConfig(Review())).VerifyCode(CodeBody("424242", "Review@Example.com"));

        Assert.Equal("review@example.com", result.Email);
        Assert.Equal(MobileSessionKindConstants.Candidate, SessionOf(result.RefreshToken).Kind);
        Assert.Empty(EmailSender.Sent);
        Assert.Empty(Tokens());
    }

    [Theory]
    [InlineData("false", Slug, "review@example.com", "424242", "review@example.com", Slug, "424242")]   // switch off: inert
    [InlineData("true", "another-tenant", "review@example.com", "424242", "review@example.com", Slug, "424242")]   // configured for another tenant
    [InlineData("true", Slug, "review@example.com", "424242", "someone@example.com", Slug, "424242")]   // another address
    [InlineData("true", Slug, "review@example.com", "424242", "review@example.com", Slug, "424243")]   // another code
    [InlineData("true", Slug, "review@example.com", "", "review@example.com", Slug, "000000")]   // no code configured
    [InlineData("true", Slug, "review@example.com", "12345", "review@example.com", Slug, "123450")]   // malformed configured code
    public async Task ReviewCode_IsInertUnlessEveryConditionHolds(string enabled, string cfgSlug, string cfgEmail, string cfgCode, string email, string slug, string code)
    {
        var config = CandidateConfig(Review(enabled, cfgSlug, cfgEmail, cfgCode));

        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth(config).VerifyCode(CodeBody(code, email, slug)));
        Assert.Empty(Sessions());
    }

    [Fact]
    public async Task ReviewCode_DoesNotWorkWhenTheSwitchIsMissingAltogether()
    {
        var values = Review();
        values.Remove("DemoSite:CandidateLinksEnabled");

        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => BuildCandidateAuth(CandidateConfig(values)).VerifyCode(CodeBody("424242", "review@example.com")));
    }

    // ---------- agencies ----------

    [Fact]
    public async Task SearchAgencies_FindsByNameFragment_WithSlugAndLogo_AndSkipsUnfinishedTenants()
    {
        using (var context = OpenTenantContext())
        {
            context.Company.Add(new TenantEntity.Company { Name = "Acme Staffing", LogoUrl = "https://cdn.example/acme.png" });
            context.SaveChanges();
        }
        using (var admin = OpenAdminContext())
        {
            admin.Tenant.Add(new AdminEntity.Tenant { Name = "Acme Pending", Slug = "acme-pending", IsCreated = false });
            admin.Tenant.Add(new AdminEntity.Tenant { Name = "Zeta Health", Slug = "zeta-health", IsCreated = true });
            admin.SaveChanges();
        }

        var result = await BuildCandidateAuth().SearchAgencies("  CME ");

        var agency = Assert.Single(result.Items);
        Assert.Equal("Acme Staffing", agency.Name);
        Assert.Equal(Slug, agency.Slug);
        Assert.Equal("https://cdn.example/acme.png", agency.LogoUrl);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a")]
    public async Task SearchAgencies_NeedsAtLeastTwoCharacters(string? q)
        => Assert.Empty((await BuildCandidateAuth().SearchAgencies(q)).Items);

    [Fact]
    public async Task SearchAgencies_ReturnsAtMostTenByName()
    {
        using (var admin = OpenAdminContext())
        {
            for (var i = 0; i < 14; i++)
                admin.Tenant.Add(new AdminEntity.Tenant { Name = $"Agency {i:00}", Slug = $"agency-{i:00}", IsCreated = true });
            admin.SaveChanges();
        }

        var result = await BuildCandidateAuth().SearchAgencies("agency");

        Assert.Equal(10, result.Items.Count);
        Assert.Equal(result.Items.OrderBy(x => x.Name).Select(x => x.Name), result.Items.Select(x => x.Name));
        Assert.All(result.Items, x => Assert.Null(x.LogoUrl));
    }

    // ---------- request-link ----------

    [Fact]
    public async Task RequestLink_QueuesAMobileChannelRequest_WithANormalizedEmail()
    {
        userContext.IpAddress = "198.51.100.7";

        await BuildCandidateAuth().RequestLink(new CandidateMobileRequestLinkModel { TenantSlug = $" {Slug.ToUpperInvariant()} ", Email = $"  {CandidateEmail.ToUpperInvariant()} " });

        Assert.True(Dispatcher.Reader.TryRead(out var request));
        Assert.Equal(TenantId, request.TenantId);
        Assert.Equal(CandidateEmail, request.EmailNormalized);
        Assert.Equal("198.51.100.7", request.RequestIp);
        Assert.Equal(CandidateLoginChannelConstants.Mobile, request.Channel);
    }

    [Fact]
    public async Task RequestLink_AnUnknownAgency_QueuesNothing_AndDoesNotThrow()
    {
        await BuildCandidateAuth().RequestLink(new CandidateMobileRequestLinkModel { TenantSlug = "no-such-agency", Email = CandidateEmail });

        Assert.False(Dispatcher.Reader.TryRead(out _));
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    public async Task RequestLink_RejectsABadEmailShape(string email)
        => await Assert.ThrowsAnyAsync<Exception>(() => BuildCandidateAuth().RequestLink(new CandidateMobileRequestLinkModel { TenantSlug = Slug, Email = email }));

    // ---------- refresh (candidate branch) ----------

    private async Task<CandidateLoginResponseModel> SignInCandidate(string deviceId = "phone-1")
    {
        var (code, _, _) = await IssueMobileEmail(addCandidate: !TenantHasCandidate());
        return await BuildCandidateAuth().VerifyCode(CodeBody(code, deviceId: deviceId));
    }

    private bool TenantHasCandidate()
    {
        using var context = OpenTenantContext();
        return context.Candidate.Any();
    }

    [Fact]
    public async Task Refresh_ACandidateSession_RotatesAndIssuesACandidateAccessToken()
    {
        var login = await SignInCandidate();

        var refreshed = await BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken });

        Assert.NotEqual(login.RefreshToken, refreshed.RefreshToken);
        var jwt = Read(refreshed.AccessToken);
        Assert.Contains("hirehub-candidate", jwt.Audiences);
        Assert.Equal(CandidateEmail, jwt.Claims.Single(x => x.Type == CandidateClaimTypes.Email).Value);
        Assert.Equal(SessionOf(refreshed.RefreshToken).Id.ToString(), jwt.Claims.Single(x => x.Type == MobileClaimTypes.SessionId).Value);
        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.Rotated, SessionOf(login.RefreshToken).RevokedReason);
        Assert.Equal(MobileSessionKindConstants.Candidate, SessionOf(refreshed.RefreshToken).Kind);
        Assert.True(SessionOf(refreshed.RefreshToken).ExpiresAt > DateTime.UtcNow.AddDays(89));
    }

    [Fact]
    public async Task Refresh_AReusedCandidateToken_RevokesTheDeviceChain()
    {
        var login = await SignInCandidate();
        var rotated = await BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken });

        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken }));

        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.ReuseDetected, SessionOf(rotated.RefreshToken).RevokedReason);
    }

    [Fact]
    public async Task Refresh_ACandidateWhoseRecordsAreGone_IsInvalid_AndTheDeviceIsRevoked()
    {
        var login = await SignInCandidate();
        using (var context = OpenTenantContext())
        {
            context.Candidate.RemoveRange(context.Candidate);
            context.SaveChanges();
        }

        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken }));

        Assert.Equal(TenantEntity.MobileSessionRevokedReasons.AccountDisabled, SessionOf(login.RefreshToken).RevokedReason);
    }

    [Fact]
    public async Task Refresh_ACandidateExpiredSession_IsInvalid()
    {
        var login = await SignInCandidate();
        using (var context = OpenTenantContext())
        {
            context.MobileSession.Single().ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
            context.SaveChanges();
        }

        await Assert.ThrowsAsync<InvalidRefreshTokenException>(() => BuildAuth().Refresh(new RefreshRequestModel { RefreshToken = login.RefreshToken }));
    }
}

/// <summary>The code helper itself: shape, salting and constant-time matching.</summary>
public class CandidateLoginCodeTests
{
    [Fact]
    public void Generate_ReturnsSixDigits_AndVaries()
    {
        var codes = Enumerable.Range(0, 200).Select(_ => CandidateLoginCode.Generate()).ToList();

        Assert.All(codes, c => Assert.Matches("^[0-9]{6}$", c));
        Assert.True(codes.Distinct().Count() > 150);
    }

    [Theory]
    [InlineData("123456", true)]
    [InlineData("000000", true)]
    [InlineData("12345", false)]
    [InlineData("1234567", false)]
    [InlineData("12 456", false)]
    [InlineData("١٢٣٤٥٦", false)]
    [InlineData(null, false)]
    public void IsWellFormed_AcceptsExactlySixAsciiDigits(string? code, bool expected)
        => Assert.Equal(expected, CandidateLoginCode.IsWellFormed(code));

    [Fact]
    public void Hash_IsSaltedByTheRowId_AndMatchesConstantTime()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        Assert.NotEqual(CandidateLoginCode.Hash(a, "123456"), CandidateLoginCode.Hash(b, "123456"));
        Assert.Equal(64, CandidateLoginCode.Hash(a, "123456").Length);
        Assert.True(CandidateLoginCode.Matches(a, "123456", CandidateLoginCode.Hash(a, "123456")));
        Assert.False(CandidateLoginCode.Matches(b, "123456", CandidateLoginCode.Hash(a, "123456")));
        Assert.False(CandidateLoginCode.Matches(a, "123457", CandidateLoginCode.Hash(a, "123456")));
        Assert.False(CandidateLoginCode.Matches(a, "123456", null));
    }
}
