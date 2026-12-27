using System.Net;
using System.Text.Json;

namespace Nullref.HireHub.MobileApi.Tests;

public class HostEndpointTests : IClassFixture<MobileApiFactory>
{
    private readonly HttpClient _client;

    public HostEndpointTests(MobileApiFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task AppConfig_IsAnonymous_AndReturnsConfiguredValues()
    {
        var response = await _client.GetAsync("api/v1/meta/app-config");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal("1.2.3", root.GetProperty("minSupportedVersion").GetString());
        Assert.Equal("help@hirehub.test", root.GetProperty("supportEmail").GetString());
        Assert.True(root.GetProperty("features").GetProperty("CredentialWallet").GetBoolean());
        Assert.True(root.GetProperty("features").GetProperty("Availability").GetBoolean());
        Assert.False(root.GetProperty("features").GetProperty("JobMatches").GetBoolean());
    }

    [Fact]
    public async Task Ping_IsAnonymous()
    {
        var response = await _client.GetAsync("api/v1/ping");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("ok", json.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Health_IsAnonymous()
    {
        var response = await _client.GetAsync("health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AControllerActionWithoutAnyAuthorizationAttribute_RequiresAuthentication()
    {
        var response = await _client.GetAsync("api/v1/probe");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AControllerActionWithoutAnyAuthorizationAttribute_RejectsAGarbageBearerToo()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/probe");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "not-a-jwt");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
