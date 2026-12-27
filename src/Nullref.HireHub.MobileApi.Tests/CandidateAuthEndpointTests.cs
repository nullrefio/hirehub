using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntityTenant = Nullref.HireHub.DataStorage.AdminDataContext.Entity.Tenant;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>The candidate side of the mobile host end to end (MOBILE-APP-PLAN.md sections 3.3, 3.4, 7.5 and 8): agency search, request-link (always 202, queued send),
/// verify by link and by code, refresh, the candidate sessions and the shared sign-out and device routes, and the cross-side 401s.</summary>
public class CandidateAuthEndpointTests : MobileAuthEndpointTestBase
{
    private const string CandidateEmail = "nurse@example.com";

    public CandidateAuthEndpointTests()
    {
        AddCandidate(Factory, CandidateEmail);
    }

    private static void AddCandidate(MobileApiFactory factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
        tenant.Candidate.Add(new TenantEntity.Candidate { FirstName = "Nia", LastName = "Nurse", Email = email });
        tenant.SaveChanges();
    }

    private Task<HttpResponseMessage> RequestLink(string email = CandidateEmail, string slug = Slug)
        => Client.PostAsJsonAsync("api/v1/auth/candidate/request-link", new { tenantSlug = slug, email, device = DeviceBody("phone-1") });

    private Task<HttpResponseMessage> VerifyCode(string code, string email = CandidateEmail, string slug = Slug, string deviceId = "phone-1", HttpClient? client = null)
        => (client ?? Client).PostAsJsonAsync("api/v1/auth/candidate/verify-code", new { tenantSlug = slug, email, code, device = DeviceBody(deviceId) });

    private Task<HttpResponseMessage> VerifyLink(string token, string slug = Slug, string deviceId = "phone-1")
        => Client.PostAsJsonAsync("api/v1/auth/candidate/verify", new { tenantSlug = slug, token, device = DeviceBody(deviceId) });

    /// <summary>Asks for the email and returns the code and link token the worker sent.</summary>
    private async Task<(string Code, string Token)> RequestAndRead(int expectedEmails = 1)
    {
        Assert.Equal(HttpStatusCode.Accepted, (await RequestLink()).StatusCode);
        var sent = await Factory.Emails.WaitFor(expectedEmails);
        Assert.Equal(expectedEmails, sent.Count);
        return Parse(sent[^1].Body);
    }

    private static (string Code, string Token) Parse(string body)
    {
        var code = Regex.Match(body, @"^(\d{6})\r?$", RegexOptions.Multiline).Groups[1].Value;
        var start = body.IndexOf("#token=", StringComparison.Ordinal) + "#token=".Length;
        var end = body.IndexOfAny(['\r', '\n', ' '], start);
        return (code, body[start..(end < 0 ? body.Length : end)]);
    }

    private async Task<(string AccessToken, string RefreshToken)> SignInCandidate(string deviceId = "phone-1")
    {
        var (code, _) = await RequestAndRead(Factory.Emails.Sent.Count + 1);
        var response = await VerifyCode(code, deviceId: deviceId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tokens = await ReadTokens(response);
        return (tokens.AccessToken, tokens.RefreshToken);
    }

    // ---------- agencies ----------

    [Fact]
    public async Task Agencies_IsAnonymous_AndReturnsNameSlugAndLogo()
    {
        var response = await Client.GetAsync("api/v1/auth/candidate/agencies?q=acm");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("Acme Staffing", item.GetProperty("name").GetString());
        Assert.Equal(Slug, item.GetProperty("slug").GetString());
        Assert.True(item.TryGetProperty("logoUrl", out _));
    }

    [Theory]
    [InlineData("api/v1/auth/candidate/agencies")]
    [InlineData("api/v1/auth/candidate/agencies?q=a")]
    [InlineData("api/v1/auth/candidate/agencies?q=zzz-nothing")]
    public async Task Agencies_WithATooShortOrUnmatchedQuery_IsEmpty(string url)
    {
        var response = await Client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Empty(json.RootElement.GetProperty("items").EnumerateArray());
    }

    // ---------- request-link ----------

    [Fact]
    public async Task RequestLink_AlwaysAnswers202WithTheSameBody_AndOnlyAKnownCandidateGetsAnEmailWithLinkAndCode()
    {
        var known = await RequestLink();
        var unknownEmail = await RequestLink("nobody@example.com");
        var unknownAgency = await RequestLink(slug: "no-such-agency");

        Assert.Equal(HttpStatusCode.Accepted, known.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, unknownEmail.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, unknownAgency.StatusCode);
        Assert.Equal(await known.Content.ReadAsStringAsync(), await unknownEmail.Content.ReadAsStringAsync());
        Assert.Equal(await known.Content.ReadAsStringAsync(), await unknownAgency.Content.ReadAsStringAsync());

        var sent = await Factory.Emails.WaitFor(1);
        await Task.Delay(300);   // give a wrongly sent second email the chance to show up
        var email = Assert.Single(Factory.Emails.Sent);
        Assert.Equal(CandidateEmail, email.ToEmail);
        var (code, token) = Parse(email.Body);
        Assert.Matches("^[0-9]{6}$", code);
        Assert.False(string.IsNullOrEmpty(token));
        Assert.Contains($"https://hirehub.test/careers/{Slug}/my/verify#token={token}", email.Body);
        Assert.Single(sent);
    }

    [Fact]
    public async Task RequestLink_SendsAtMostThreeEmailsPerFifteenMinutes()
    {
        for (var i = 0; i < 4; i++)
            Assert.Equal(HttpStatusCode.Accepted, (await RequestLink()).StatusCode);

        await Factory.Emails.WaitFor(3);
        await Task.Delay(400);

        Assert.Equal(3, Factory.Emails.Sent.Count);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    public async Task RequestLink_WithABadEmailShape_IsA400(string email)
        => Assert.Equal(HttpStatusCode.BadRequest, (await RequestLink(email)).StatusCode);

    // ---------- verify-code ----------

    [Fact]
    public async Task VerifyCode_SignsIn_AndTheAccessTokenOpensTheCandidateArea()
    {
        var (code, _) = await RequestAndRead();

        var response = await VerifyCode(code);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.StartsWith($"{Slug}.", root.GetProperty("refreshToken").GetString());
        Assert.Equal(Slug, root.GetProperty("tenantSlug").GetString());
        Assert.Equal(CandidateEmail, root.GetProperty("email").GetString());
        Assert.True(root.GetProperty("accessTokenExpiresAtUtc").GetDateTime() > DateTime.UtcNow.AddMinutes(55));
        Assert.True(root.GetProperty("refreshTokenExpiresAtUtc").GetDateTime() > DateTime.UtcNow.AddDays(89));

        var sessions = await Send(HttpMethod.Get, "api/v1/candidate/sessions", root.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, sessions.StatusCode);
        using var list = JsonDocument.Parse(await sessions.Content.ReadAsStringAsync());
        var device = Assert.Single(list.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("phone-1", device.GetProperty("deviceId").GetString());
        Assert.True(device.GetProperty("isCurrent").GetBoolean());
    }

    [Fact]
    public async Task VerifyCode_IsSingleUse()
    {
        var (code, _) = await RequestAndRead();
        Assert.Equal(HttpStatusCode.OK, (await VerifyCode(code)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await VerifyCode(code, deviceId: "phone-2")).StatusCode);
    }

    [Fact]
    public async Task VerifyCode_FiveWrongAttemptsBurnTheToken_SoEvenTheRightCodeIsA400()
    {
        var (code, token) = await RequestAndRead();
        var wrong = code == "000000" ? "000001" : "000000";

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await VerifyCode(wrong)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await VerifyCode(code)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await VerifyLink(token)).StatusCode);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("abcdef")]
    [InlineData("")]
    public async Task VerifyCode_WithAMalformedCode_IsA400(string code)
    {
        await RequestAndRead();

        Assert.Equal(HttpStatusCode.BadRequest, (await VerifyCode(code)).StatusCode);
    }

    [Fact]
    public async Task VerifyCode_ForAnotherEmailOrAgency_IsA400WithNoHint()
    {
        var (code, _) = await RequestAndRead();

        var otherEmail = await VerifyCode(code, "other@example.com");
        var otherAgency = await VerifyCode(code, slug: "no-such-agency");

        Assert.Equal(HttpStatusCode.BadRequest, otherEmail.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, otherAgency.StatusCode);
        Assert.Equal(await WithoutTraceId(otherEmail), await WithoutTraceId(otherAgency));
    }

    private static async Task<string> WithoutTraceId(HttpResponseMessage response)
        => Regex.Replace(await response.Content.ReadAsStringAsync(), "\"traceId\":\"[^\"]*\"", string.Empty);

    // ---------- verify (link) ----------

    [Fact]
    public async Task Verify_TheLinkToken_SignsIn_IsSingleUse_AndKillsTheCode()
    {
        var (code, token) = await RequestAndRead();

        var response = await VerifyLink(token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tokens = await ReadTokens(response);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, "api/v1/candidate/sessions", tokens.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await VerifyLink(token, deviceId: "phone-2")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await VerifyCode(code, deviceId: "phone-2")).StatusCode);
    }

    [Fact]
    public async Task Verify_GarbageOrAnotherAgenciesToken_IsA400()
    {
        var (_, token) = await RequestAndRead();

        Assert.Equal(HttpStatusCode.BadRequest, (await VerifyLink("garbage")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await VerifyLink(token, slug: "no-such-agency")).StatusCode);
    }

    [Fact]
    public async Task CandidateSignInCalls_AreLimitedToTenPerMinutePerAddress()
    {
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await VerifyCode("123456")).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await VerifyCode("123456")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Client.GetAsync("api/v1/auth/candidate/agencies?q=acme")).StatusCode);
    }

    // ---------- refresh ----------

    [Fact]
    public async Task Refresh_ACandidateRefreshToken_RotatesAndTheNewAccessTokenWorks_ButTheOldTokenIsDead()
    {
        var first = await SignInCandidate();

        var refreshed = await PostRefresh(first.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var second = await ReadTokens(refreshed);
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, "api/v1/candidate/sessions", second.AccessToken)).StatusCode);

        // Presenting the rotated token again is reuse: 401, and the live successor dies with the chain.
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefresh(first.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefresh(second.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Refresh_AfterTheCandidateWasDeleted_Is401()
    {
        var first = await SignInCandidate();
        using (var scope = Factory.Services.CreateScope())
        {
            var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
            tenant.Candidate.RemoveRange(tenant.Candidate);
            tenant.SaveChanges();
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefresh(first.RefreshToken)).StatusCode);
    }

    // ---------- sessions, logout, devices ----------

    [Fact]
    public async Task CandidateSessions_ListsOwnDevices_AndDeleteSignsOneOut()
    {
        var phone = await SignInCandidate("phone");
        var tablet = await SignInCandidate("tablet");
        await SignIn("recruiter-phone");   // a recruiter's session of the same tenant must never show up

        var list = await Send(HttpMethod.Get, "api/v1/candidate/sessions", phone.AccessToken);
        using var json = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        var items = json.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["phone", "tablet"], items.Select(x => x.GetProperty("deviceId").GetString()!).Order());
        var tabletId = items.Single(x => x.GetProperty("deviceId").GetString() == "tablet").GetProperty("id").GetGuid();

        var delete = await Send(HttpMethod.Delete, $"api/v1/candidate/sessions/{tabletId}", phone.AccessToken);

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefresh(tablet.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Delete, $"api/v1/candidate/sessions/{tabletId}", phone.AccessToken)).StatusCode);   // idempotent, like the recruiter side
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Delete, $"api/v1/candidate/sessions/{Guid.NewGuid()}", phone.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostRefresh(phone.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task CandidateSessions_ARecruitersSessionIdIsNotFoundForACandidate()
    {
        var phone = await SignInCandidate("phone");
        var staff = await SignIn("recruiter-phone");
        var staffList = await Send(HttpMethod.Get, "api/v1/recruiter/sessions", staff.AccessToken);
        using var json = JsonDocument.Parse(await staffList.Content.ReadAsStringAsync());
        var staffSessionId = json.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid();

        var response = await Send(HttpMethod.Delete, $"api/v1/candidate/sessions/{staffSessionId}", phone.AccessToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostRefresh(staff.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Logout_WithACandidateToken_EndsTheDevice()
    {
        var phone = await SignInCandidate();

        var response = await Send(HttpMethod.Post, "api/v1/auth/logout", phone.AccessToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefresh(phone.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task DevicesCurrent_AcceptsACandidateToken_AndStillAStaffToken()
    {
        var candidate = await SignInCandidate();
        var staff = await SignIn();
        var body = new { deviceId = "phone-1", platform = "Ios", pushToken = "fcm-1", appVersion = "1.0.0" };

        var candidateResponse = await Send(HttpMethod.Put, "api/v1/devices/current", candidate.AccessToken, body);
        var staffResponse = await Send(HttpMethod.Put, "api/v1/devices/current", staff.AccessToken, new { deviceId = "device-1", platform = "Ios", appVersion = "1.0.0" });

        Assert.Equal(HttpStatusCode.OK, candidateResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, staffResponse.StatusCode);
        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
        var registrations = tenant.DeviceRegistration.ToList();
        Assert.Equal(2, registrations.Count);
        var parties = tenant.Party.ToList();
        Assert.Equal(CandidateEmail, parties.Single(x => x.Id == registrations.Single(r => r.DeviceId == "phone-1").PartyId).CandidateEmail);
        Assert.Equal(UserId, parties.Single(x => x.Id == registrations.Single(r => r.DeviceId == "device-1").PartyId).StaffUserId);
    }

    // ---------- cross-side ----------

    [Theory]
    [InlineData("GET", "api/v1/recruiter/me")]
    [InlineData("GET", "api/v1/recruiter/sessions")]
    public async Task ARealCandidateAccessToken_OnARecruiterRoute_Is401(string method, string url)
    {
        var candidate = await SignInCandidate();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, candidate.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task AStaffToken_OnCandidateSessions_Is401_MobileAndWebAlike()
    {
        var staff = await SignIn();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "api/v1/candidate/sessions", staff.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "api/v1/candidate/sessions", WebStaffToken())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "api/v1/candidate/sessions", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "api/v1/candidate/sessions", "not.a.jwt")).StatusCode);
    }

    [Fact]
    public async Task ACandidateTokenForADeviceWithoutASessionClaim_StillListsNothingCurrent()
    {
        // A candidate JWT minted the way the website does (no session claim): valid on the candidate area, but no device is current.
        var response = await Send(HttpMethod.Get, "api/v1/candidate/sessions", CandidateToken());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Empty(json.RootElement.GetProperty("items").EnumerateArray());
    }

    // ---------- review demo ----------

    [Fact]
    public async Task ReviewCode_SignsTheReviewAddressIn_OnTheDemoTenantOnly()
    {
        using var factory = new MobileApiFactory
        {
            ExtraSettings =
            {
                ["DemoSite:CandidateLinksEnabled"] = "true",
                ["DemoSite:CandidateReviewTenantSlug"] = "acme",
                ["DemoSite:CandidateReviewEmail"] = "review@example.com",
                ["DemoSite:CandidateReviewCode"] = "424242",
            },
        };
        using (var scope = factory.Services.CreateScope())
        {
            var admin = scope.ServiceProvider.GetRequiredService<AdminDataContextType>();
            admin.Tenant.Add(new AdminEntityTenant(factory.TenantId) { Name = "Acme Staffing", Slug = "acme", IsCreated = true });
            admin.Tenant.Add(new AdminEntityTenant { Name = "Other Agency", Slug = "other", IsCreated = true });
            admin.SaveChanges();
        }

        using var client = factory.CreateClient();
        var ok = await VerifyCode("424242", "review@example.com", client: client);
        var otherTenant = await VerifyCode("424242", "review@example.com", slug: "other", client: client);
        var otherAddress = await VerifyCode("424242", "someone@example.com", client: client);
        var otherCode = await VerifyCode("424243", "review@example.com", client: client);

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var tokens = await ReadTokens(ok);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(new HttpRequestMessage(HttpMethod.Get, "api/v1/candidate/sessions") { Headers = { Authorization = new("Bearer", tokens.AccessToken) } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, otherTenant.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, otherAddress.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, otherCode.StatusCode);
    }

    [Fact]
    public async Task ReviewCode_IsInert_WhenTheDemoSwitchIsOff()
    {
        using var factory = new MobileApiFactory
        {
            ExtraSettings =
            {
                ["DemoSite:CandidateLinksEnabled"] = "false",
                ["DemoSite:CandidateReviewTenantSlug"] = "acme",
                ["DemoSite:CandidateReviewEmail"] = "review@example.com",
                ["DemoSite:CandidateReviewCode"] = "424242",
            },
        };
        using (var scope = factory.Services.CreateScope())
        {
            var admin = scope.ServiceProvider.GetRequiredService<AdminDataContextType>();
            admin.Tenant.Add(new AdminEntityTenant(factory.TenantId) { Name = "Acme Staffing", Slug = "acme", IsCreated = true });
            admin.SaveChanges();
        }

        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.BadRequest, (await VerifyCode("424242", "review@example.com", client: client)).StatusCode);
    }
}
