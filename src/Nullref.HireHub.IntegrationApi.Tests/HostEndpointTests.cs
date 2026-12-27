using System.Net;
using System.Text.Json;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>The parts of the host that need no token (/health, Swagger) and the shared exception handlers
/// moved into Nullref.HireHub.Hosting (404 and the new 409 with its machine-readable code).</summary>
public class HostEndpointTests : IClassFixture<IntegrationApiFactory>
{
    private readonly IntegrationApiFactory _factory;
    private readonly HttpClient _client;

    public HostEndpointTests(IntegrationApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<HttpResponseMessage> GetWithNewToken(string url)
    {
        var token = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(token, _factory.TenantId, null, integrationClientId: _factory.DefaultClientId);
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }

    [Fact]
    public async Task Health_IsAnonymous_AndHealthy()
    {
        var response = await _client.GetAsync("health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Swagger_IsPublic_AndDocumentsThePingEndpointOnly()
    {
        var response = await _client.GetAsync("swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("HireHub Integration API", document.RootElement.GetProperty("info").GetProperty("title").GetString());
        var paths = document.RootElement.GetProperty("paths").EnumerateObject().Select(x => x.Name).ToList();
        Assert.Contains("/api/v1/ping", paths);
        Assert.DoesNotContain(paths, x => x.Contains("/machine", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(paths, x => x.Contains("/probe", StringComparison.OrdinalIgnoreCase)); // test-only controller is hidden
    }

    [Fact]
    public async Task ACrossOriginRequestAndPreflight_GetNoCorsHeaders_SoABrowserCannotCallTheApi()
    {
        var get = new HttpRequestMessage(HttpMethod.Get, "health");
        get.Headers.Add("Origin", "https://evil.example");
        var preflight = new HttpRequestMessage(HttpMethod.Options, "api/v1/ping");
        preflight.Headers.Add("Origin", "https://evil.example");
        preflight.Headers.Add("Access-Control-Request-Method", "GET");

        foreach (var request in new[] { get, preflight })
        {
            var response = await _client.SendAsync(request);
            Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"), "the IntegrationApi must send no CORS headers");
        }
    }

    [Fact]
    public async Task SwaggerUi_IsPublic()
        => Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("swagger/index.html")).StatusCode);

    [Fact]
    public async Task TheOldRestApiMachineRoute_DoesNotExistHere()
        => Assert.Equal(HttpStatusCode.NotFound, (await GetWithNewToken("api/v1/machine/ping")).StatusCode);

    [Fact]
    public async Task ANotFoundServiceException_Becomes404_ThroughTheSharedHandler()
        => Assert.Equal(HttpStatusCode.NotFound, (await GetWithNewToken("api/v1/probe/not-found")).StatusCode);

    [Fact]
    public async Task ACodedForbiddenException_Becomes403_WithItsStableCode_ThroughTheSharedHandler()
    {
        var response = await GetWithNewToken("api/v1/probe/forbidden");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(403, document.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("blocked", document.RootElement.GetProperty("code").GetString());
        Assert.Equal("Not allowed.", document.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task AConflictException_Becomes409_WithItsStableCode_ThroughTheSharedHandler()
    {
        var response = await GetWithNewToken("api/v1/probe/conflict");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(409, document.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("duplicate_application", document.RootElement.GetProperty("code").GetString());
        Assert.Equal("Already applied.", document.RootElement.GetProperty("detail").GetString());
    }
}
