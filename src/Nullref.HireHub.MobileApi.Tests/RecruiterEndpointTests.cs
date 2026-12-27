using System.Net;
using System.Text.Json;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>The staff-only routes: the profile, the signed-in devices and the push registration, plus the proof that a token of the other side gets a 401.</summary>
public class RecruiterEndpointTests : MobileAuthEndpointTestBase
{
    [Theory]
    [InlineData("GET", "api/v1/recruiter/me")]
    [InlineData("GET", "api/v1/recruiter/sessions")]
    [InlineData("DELETE", "api/v1/recruiter/sessions/3fa85f64-5717-4562-b3fc-2c963f66afa6")]
    [InlineData("PUT", "api/v1/devices/current")]
    [InlineData("POST", "api/v1/auth/logout")]
    public async Task EveryStaffRoute_WithoutAToken_Is401(string method, string url)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, null, method == "PUT" ? new { } : null)).StatusCode);

    [Theory]
    [InlineData("GET", "api/v1/recruiter/me")]
    [InlineData("GET", "api/v1/recruiter/sessions")]
    [InlineData("DELETE", "api/v1/recruiter/sessions/3fa85f64-5717-4562-b3fc-2c963f66afa6")]
    public async Task EveryStaffOnlyRoute_WithACandidateToken_Is401(string method, string url)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, CandidateToken())).StatusCode);

    [Theory]
    [InlineData("GET", "api/v1/candidate/home")]
    [InlineData("GET", "api/v1/candidate/sessions")]
    [InlineData("DELETE", "api/v1/candidate/sessions/3fa85f64-5717-4562-b3fc-2c963f66afa6")]
    public async Task TheCandidateArea_WithAStaffToken_Is401(string method, string url)
    {
        var signedIn = await SignIn();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, signedIn.AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, WebStaffToken())).StatusCode);
    }

    [Fact]
    public async Task Me_ReturnsTheProfileOfTheTokensUser()
    {
        var signedIn = await SignIn();

        var response = await Send(HttpMethod.Get, "api/v1/recruiter/me", signedIn.AccessToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal(UserId, root.GetProperty("userId").GetGuid());
        Assert.Equal(Email, root.GetProperty("email").GetString());
        Assert.Equal("Acme Staffing", root.GetProperty("tenantName").GetString());
        Assert.Equal(Slug, root.GetProperty("tenantSlug").GetString());
        Assert.Equal(Factory.TenantId, root.GetProperty("tenantId").GetGuid());
        Assert.Equal(["ViewCandidates", "ViewKanbanBoard"], root.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()!).Order().ToArray());
    }

    [Fact]
    public async Task Me_ForAUserDeactivatedAfterSigningIn_Is401()
    {
        var signedIn = await SignIn();
        SetUserActive(false);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, "api/v1/recruiter/me", signedIn.AccessToken)).StatusCode);
    }

    [Fact]
    public async Task Sessions_ListsTheDevices_AndMarksTheCallingOneAsCurrent()
    {
        var phone = await SignIn("phone");
        await SignIn("tablet");

        var response = await Send(HttpMethod.Get, "api/v1/recruiter/sessions", phone.AccessToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var items = json.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        var current = Assert.Single(items, x => x.GetProperty("isCurrent").GetBoolean());
        Assert.Equal("phone", current.GetProperty("deviceId").GetString());
        Assert.False(json.RootElement.GetRawText().Contains("refreshToken", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Sessions_DeletingAnotherDevice_KillsItsRefreshToken_AndNotTheCallers()
    {
        var phone = await SignIn("phone");
        var tablet = await SignIn("tablet");
        using var list = JsonDocument.Parse(await (await Send(HttpMethod.Get, "api/v1/recruiter/sessions", phone.AccessToken)).Content.ReadAsStringAsync());
        var tabletId = list.RootElement.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("deviceId").GetString() == "tablet").GetProperty("id").GetGuid();

        var delete = await Send(HttpMethod.Delete, $"api/v1/recruiter/sessions/{tabletId}", phone.AccessToken);

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostRefresh(tablet.RefreshToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostRefresh(phone.RefreshToken)).StatusCode);
    }

    [Fact]
    public async Task Sessions_DeletingAnUnknownSession_Is404()
    {
        var signedIn = await SignIn();

        var response = await Send(HttpMethod.Delete, $"api/v1/recruiter/sessions/{Guid.NewGuid()}", signedIn.AccessToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Devices_PutRegistersTheDevice_AndNeverEchoesTheToken()
    {
        var signedIn = await SignIn();

        var response = await Send(HttpMethod.Put, "api/v1/devices/current", signedIn.AccessToken,
            new { deviceId = "device-1", platform = "Android", pushToken = "fcm-secret-token", appVersion = "1.2.0", locale = "en-US", timeZone = "America/Chicago" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("fcm-secret-token", text);
        using var json = JsonDocument.Parse(text);
        Assert.True(json.RootElement.GetProperty("hasPushToken").GetBoolean());
        Assert.Equal("Android", json.RootElement.GetProperty("platform").GetString());
    }

    [Fact]
    public async Task Devices_PutWithAnIncompleteBody_Is400()
    {
        var signedIn = await SignIn();

        var response = await Send(HttpMethod.Put, "api/v1/devices/current", signedIn.AccessToken, new { platform = "Ios", appVersion = "1.0.0" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
