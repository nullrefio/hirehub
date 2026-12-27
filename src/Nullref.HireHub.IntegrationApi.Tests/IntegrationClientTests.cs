using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.Common.ModelBases;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Models;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>
/// Chunk 46b against the real IntegrationApi pipeline (in-memory databases): a token bound to an active client acts as
/// that client; a legacy token bound to none may only ping (200 with null client fields) and gets 403
/// <c>token_not_bound_to_client</c> everywhere else; a missing or inactive client gets 403
/// <c>integration_client_inactive</c> on EVERY /api path including ping (the kill switch); and the 1-minute client
/// cache is evicted when the client is changed through IntegrationClientService.
/// </summary>
public class IntegrationClientTests : IClassFixture<IntegrationApiFactory>
{
    private const string PingUrl = "api/v1/ping";
    private const string ProbeUrl = "api/v1/probe";

    private readonly IntegrationApiFactory _factory;
    private readonly HttpClient _client;

    public IntegrationClientTests(IntegrationApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private Task<HttpResponseMessage> Send(HttpMethod method, string url, string token)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> Get(string url, string token) => Send(HttpMethod.Get, url, token);

    private string NewToken(Guid? clientId, string name = "token")
    {
        var token = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(token, _factory.TenantId, null, name, clientId);
        return token;
    }

    private static async Task AssertForbidden(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        // The same RFC 7807 shape the 404/409 handlers produce.
        Assert.Equal(403, document.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(code, document.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("detail").GetString()));
        Assert.True(document.RootElement.TryGetProperty("title", out _));
        Assert.True(document.RootElement.TryGetProperty("type", out _));
        Assert.True(document.RootElement.TryGetProperty("traceId", out _));
    }

    private async Task<IntegrationClientModel> WithService(Func<IIntegrationClientService, Task<IntegrationClientModel>> action)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IUserContextService>().TenantId = _factory.TenantId;
        return await action(scope.ServiceProvider.GetRequiredService<IIntegrationClientService>());
    }

    // ---------- a bound token ----------

    [Fact]
    public async Task Ping_BoundToken_ActsAsItsClient()
    {
        var clientId = _factory.SeedClient("northwind-therapy", "Northwind Therapy Partners");
        var token = NewToken(clientId, "prod key");

        var response = await Get(PingUrl, token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Northwind Therapy Partners", document.RootElement.GetProperty("clientName").GetString());
        Assert.Equal("northwind-therapy", document.RootElement.GetProperty("clientSlug").GetString());
        Assert.Equal("prod key", document.RootElement.GetProperty("tokenName").GetString());
    }

    [Fact]
    public async Task TwoTokensOfTheSameClient_ActAsTheSameClient_AndTwoClientsStayApart()
    {
        var a = _factory.SeedClient("rotate-a", "Rotate A");
        var b = _factory.SeedClient("rotate-b", "Rotate B");
        var a1 = NewToken(a, "a old");
        var a2 = NewToken(a, "a new");
        var b1 = NewToken(b, "b only");

        var pingA1 = await (await Get(ProbeUrl, a1)).Content.ReadFromJsonAsync<ProbeResult>();
        var pingA2 = await (await Get(ProbeUrl, a2)).Content.ReadFromJsonAsync<ProbeResult>();
        var pingB1 = await (await Get(ProbeUrl, b1)).Content.ReadFromJsonAsync<ProbeResult>();

        Assert.Equal(a, pingA1!.Client.ClientId);
        Assert.Equal(a, pingA2!.Client.ClientId);
        Assert.NotEqual(pingA1.Client.TokenId, pingA2.Client.TokenId);
        Assert.Equal(b, pingB1!.Client.ClientId);
    }

    [Fact]
    public async Task TheClientContext_IsFilledWithEverythingTheServicesNeed()
    {
        var recruiter = Guid.NewGuid();
        var clientId = _factory.SeedClient("ctx", "Context Co", sourceLabel: "Context Board", defaultPipelineId: null, defaultRecruiterUserId: recruiter);
        var tokenId = _factory.InsertToken("hh_ctx-token", _factory.TenantId, null, "ctx token", clientId);

        var body = await (await Get(ProbeUrl, "hh_ctx-token")).Content.ReadFromJsonAsync<ProbeResult>();

        Assert.NotNull(body);
        Assert.True(body.Client.HasClient);
        Assert.Equal(clientId, body.Client.ClientId);
        Assert.Equal("Context Co", body.Client.Name);
        Assert.Equal("ctx", body.Client.Slug);
        Assert.Equal("Context Board", body.Client.SourceLabel);
        Assert.Null(body.Client.DefaultPipelineId);
        Assert.Equal(recruiter, body.Client.DefaultRecruiterUserId);
        Assert.Equal(tokenId, body.Client.TokenId);
    }

    // ---------- a legacy token bound to no client ----------

    [Fact]
    public async Task Ping_UnboundToken_Is200_WithNullClientFields_AndItsTokenName()
    {
        var token = NewToken(null, "legacy");

        var response = await Get(PingUrl, token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("clientName").ValueKind);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("clientSlug").ValueKind);
        Assert.Equal("legacy", document.RootElement.GetProperty("tokenName").GetString());
    }

    [Theory]
    [InlineData("api/v1/probe")]
    [InlineData("api/v1/probe/conflict")]
    [InlineData("api/v1/no-such-endpoint")]
    [InlineData("api/v1/ping/extra")]
    public async Task UnboundToken_EveryOtherApiRoute_Is403_TokenNotBoundToClient(string url)
        => await AssertForbidden(await Get(url, NewToken(null)), "token_not_bound_to_client");

    [Fact]
    public async Task UnboundToken_OnlyGetPingIsExempt_OtherMethodsOnPingAreForbidden()
    {
        var token = NewToken(null);

        await AssertForbidden(await Send(HttpMethod.Post, PingUrl, token), "token_not_bound_to_client");
        await AssertForbidden(await Send(HttpMethod.Delete, PingUrl, token), "token_not_bound_to_client");
    }

    [Theory]
    [InlineData("api/v1/ping/")]
    [InlineData("API/V1/PING")]
    public async Task UnboundToken_PingPathVariants_StillPing(string url)
        => Assert.Equal(HttpStatusCode.OK, (await Get(url, NewToken(null))).StatusCode);

    // ---------- inactive or missing client: the kill switch ----------

    [Fact]
    public async Task InactiveClient_IsForbidden_OnPing_AndOnEveryOtherRoute()
    {
        var clientId = _factory.SeedClient("paused", "Paused Co", isActive: false);
        var token = NewToken(clientId);

        await AssertForbidden(await Get(PingUrl, token), "integration_client_inactive");
        await AssertForbidden(await Get(ProbeUrl, token), "integration_client_inactive");
        await AssertForbidden(await Get("api/v1/no-such-endpoint", token), "integration_client_inactive");
        await AssertForbidden(await Send(HttpMethod.Post, PingUrl, token), "integration_client_inactive");
    }

    [Fact]
    public async Task MissingClientRow_IsForbidden_LikeAnInactiveClient_OnPingAndProbe()
    {
        var token = NewToken(Guid.NewGuid());

        await AssertForbidden(await Get(PingUrl, token), "integration_client_inactive");
        await AssertForbidden(await Get(ProbeUrl, token), "integration_client_inactive");
    }

    [Fact]
    public async Task Deactivating_ThroughTheService_TakesEffectAtOnce_AndReactivatingRestoresAccess()
    {
        var clientId = _factory.SeedClient("switch", "Switch Co");
        var token = NewToken(clientId);
        Assert.Equal(HttpStatusCode.OK, (await Get(PingUrl, token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Get(ProbeUrl, token)).StatusCode); // now cached

        await WithService(s => s.Deactivate(clientId));
        await AssertForbidden(await Get(PingUrl, token), "integration_client_inactive");
        await AssertForbidden(await Get(ProbeUrl, token), "integration_client_inactive");

        await WithService(s => s.Activate(clientId));
        Assert.Equal(HttpStatusCode.OK, (await Get(PingUrl, token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Get(ProbeUrl, token)).StatusCode);
    }

    [Fact]
    public async Task Updating_ThroughTheService_ShowsTheNewNameAtOnce_BecauseTheCacheIsEvicted()
    {
        var clientId = _factory.SeedClient("rename", "Old Name");
        var token = NewToken(clientId);
        await Get(PingUrl, token);

        await WithService(s => s.Update(clientId, new UpdateIntegrationClientModel { Name = "New Name", SourceLabel = "New Label" }));

        using var document = JsonDocument.Parse(await (await Get(PingUrl, token)).Content.ReadAsStringAsync());
        Assert.Equal("New Name", document.RootElement.GetProperty("clientName").GetString());
        var probe = await (await Get(ProbeUrl, token)).Content.ReadFromJsonAsync<ProbeResult>();
        Assert.Equal("New Label", probe!.Client.SourceLabel);
    }

    [Fact]
    public async Task AChangeMadeBehindTheCache_IsNotSeenUntilItIsEvicted_TheDocumentedOneMinuteLag()
    {
        var clientId = _factory.SeedClient("lag", "Lag Co");
        var token = NewToken(clientId);
        Assert.Equal(HttpStatusCode.OK, (await Get(PingUrl, token)).StatusCode);

        _factory.SetClientActiveBehindTheCache(clientId, false);
        Assert.Equal(HttpStatusCode.OK, (await Get(PingUrl, token)).StatusCode); // still served from the cache

        _factory.Services.GetRequiredService<IIntegrationClientCache>().Remove(_factory.TenantId, clientId);
        await AssertForbidden(await Get(PingUrl, token), "integration_client_inactive");
    }

    [Fact]
    public async Task AnInactiveClient_IsNeverCached_SoReactivatingBehindTheCacheWorksAtOnce()
    {
        var clientId = _factory.SeedClient("never-cached", "Never Cached", isActive: false);
        var token = NewToken(clientId);
        await AssertForbidden(await Get(PingUrl, token), "integration_client_inactive");

        _factory.SetClientActiveBehindTheCache(clientId, true);

        Assert.Equal(HttpStatusCode.OK, (await Get(PingUrl, token)).StatusCode);
    }

    // ---------- what the middleware leaves alone ----------

    [Fact]
    public async Task NonApiPaths_AreUntouched_ByTheClientMiddleware()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("swagger/v1/swagger.json")).StatusCode);
    }

    [Fact]
    public async Task InvalidToken_IsStill401WithNoBody_BeforeTheClientIsEverLooked_Up()
    {
        var response = await Get(PingUrl, "hh_not-a-real-token");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
    }
}
