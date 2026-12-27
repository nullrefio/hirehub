using System.Net;
using System.Text.Json;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>The anonymous sign-in endpoints end to end through the real pipeline (MOBILE-APP-PLAN.md sections 3.2, 3.4 and 8).</summary>
public class AuthEndpointTests : MobileAuthEndpointTestBase
{
    [Fact]
    public async Task StaffLogin_ReturnsTokensAndTheProfile_AndTheAccessTokenOpensTheRecruiterArea()
    {
        var response = await PostLogin();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.StartsWith($"{Slug}.", root.GetProperty("refreshToken").GetString());
        Assert.True(root.GetProperty("accessTokenExpiresAtUtc").GetDateTime() > DateTime.UtcNow.AddMinutes(55));
        Assert.True(root.GetProperty("refreshTokenExpiresAtUtc").GetDateTime() > DateTime.UtcNow.AddDays(89));
        var profile = root.GetProperty("profile");
        Assert.Equal("Jane", profile.GetProperty("firstName").GetString());
        Assert.Equal("Acme Staffing", profile.GetProperty("tenantName").GetString());
        Assert.Equal(Slug, profile.GetProperty("tenantSlug").GetString());
        Assert.Contains(profile.GetProperty("permissions").EnumerateArray(), x => x.GetString() == "ViewCandidates");

        var me = await Send(HttpMethod.Get, "api/v1/recruiter/me", root.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task StaffLogin_WithAWrongPasswordOrAnUnknownEmail_IsA401WithNoHint()
    {
        var wrongPassword = await PostLogin(password: "wrong-password-1");
        var unknown = await PostLogin(email: "nobody@acme.test");

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(await WithoutTraceId(wrongPassword), await WithoutTraceId(unknown));
    }

    private static async Task<string> WithoutTraceId(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        return System.Text.RegularExpressions.Regex.Replace(text, "\"traceId\":\"[^\"]*\"", string.Empty);
    }

    [Fact]
    public async Task StaffLogin_WithAnIncompleteBody_IsRejectedBeforeAnyCheck()
    {
        var response = await Client.PostAsJsonAsync("api/v1/auth/staff/login", new { email = Email, password = Password });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task StaffLogin_ADeactivatedUserCannotSignIn()
    {
        SetUserActive(false);

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostLogin()).StatusCode);
    }

    [Fact]
    public async Task StaffLogin_IsLimitedToTenPerMinutePerAddress()
    {
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await PostLogin(password: "wrong-password-1")).StatusCode);

        var eleventh = await PostLogin();

        Assert.Equal(HttpStatusCode.TooManyRequests, eleventh.StatusCode);
    }

    // ---------- refresh ----------

    [Fact]
    public async Task Refresh_RotatesTheToken_AndTheNewAccessTokenWorks()
    {
        var first = await SignIn();

        var response = await PostRefresh(first.RefreshToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var second = await ReadTokens(response);
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, "api/v1/recruiter/me", second.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task Refresh_PresentingTheOldTokenAgain_Is401_AndKillsTheNewOneToo()
    {
        var first = await SignIn();
        var second = await ReadTokens(await PostRefresh(first.RefreshToken));

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefresh(first.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefresh(second.RefreshToken)).StatusCode);
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("acme.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("nowhere.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task Refresh_AnInvalidToken_Is401(string token)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefresh(token)).StatusCode);

    [Fact]
    public async Task Refresh_AMissingToken_IsRejected()
    {
        var response = await Client.PostAsJsonAsync("api/v1/auth/refresh", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_ForADeactivatedUser_Fails()
    {
        var signedIn = await SignIn();
        SetUserActive(false);

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefresh(signedIn.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Refresh_IsLimitedToThirtyPerMinutePerAddress()
    {
        for (var i = 0; i < 30; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefresh("garbage")).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await PostRefresh("garbage")).StatusCode);
    }

    [Fact]
    public async Task Refresh_DoesNotNeedAnAccessToken_AndIgnoresAnExpiredOrBrokenOne()
    {
        var signedIn = await SignIn();

        var response = await Send(HttpMethod.Post, "api/v1/auth/refresh", "expired-or-broken", new { refreshToken = signedIn.RefreshToken });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ---------- logout ----------

    [Fact]
    public async Task Logout_EndsTheSession_SoTheRefreshTokenIsDead()
    {
        var signedIn = await SignIn();

        var logout = await Send(HttpMethod.Post, "api/v1/auth/logout", signedIn.AccessToken);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefresh(signedIn.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Logout_AfterARefresh_EndsTheNewestSession()
    {
        var first = await SignIn();
        var second = await ReadTokens(await PostRefresh(first.RefreshToken));

        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, "api/v1/auth/logout", second.AccessToken)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefresh(second.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Logout_RequiresAnAccessToken()
    {
        var signedIn = await SignIn();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, "api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostRefresh(signedIn.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Logout_WithAWebTokenThatHasNoMobileSession_IsANoOp()
        => Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Post, "api/v1/auth/logout", WebStaffToken())).StatusCode);
}
