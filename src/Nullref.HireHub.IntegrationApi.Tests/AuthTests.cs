using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.Common.ModelBases;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Services.Core.Features.ApiToken.Models;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;
using Nullref.HireHub.Services.Core.Features.Auth.Services;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>
/// End-to-end checks of API-token authentication against the real IntegrationApi pipeline (in-memory
/// databases): missing, malformed, expired, revoked and foreign (staff or candidate JWT) credentials are all a
/// bodiless 401; a valid token reaches the endpoint with its tenant and NO user. These are the machine-side
/// tests that used to live in RestApi.Tests' ApiTokenControllerIT (Chunk 45) before 46a moved machine
/// authentication into this host. The 403 cases (a token bound to no integration client, an inactive client)
/// are in <see cref="IntegrationClientTests"/> (Chunk 46b); the tokens here are bound to the factory's active default client.
/// </summary>
public class AuthTests : IClassFixture<IntegrationApiFactory>
{
    private const string PingUrl = "api/v1/ping";
    private const string ProbeUrl = "api/v1/probe";

    // The RestApi's development keys: long enough for HS256, and the exact shape of the real tokens.
    private static readonly JwtSettings Jwt = new()
    {
        Issuer = "hirehub",
        Audience = "hirehub-clients",
        SigningKey = "example-staff-signing-key-not-a-secret-replace-before-any-real-use-000000",
        CandidateAudience = "hirehub-candidate",
        CandidateSigningKey = "example-candidate-signing-key-not-a-secret-replace-before-any-real-use-000",
        ExpirationDays = 30,
        CandidateExpirationMinutes = 60,
    };

    private readonly IntegrationApiFactory _factory;
    private readonly HttpClient _client;

    public AuthTests(IntegrationApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private Task<HttpResponseMessage> Send(string url, string? bearer, string scheme = "Bearer")
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (bearer != null)
            request.Headers.Authorization = new AuthenticationHeaderValue(scheme, bearer);
        return _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> Get(string url, string? bearer) => Send(url, bearer);

    private static async Task AssertBodilessUnauthorized(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
    }

    /// <summary>Creates a token through the real service (as the staff admin endpoint does) and returns its
    /// plaintext and id.</summary>
    private async Task<(string Token, Guid Id)> CreateThroughTheService(string name = "Board A", bool neverExpires = false)
    {
        using var scope = _factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IUserContextService>().TenantId = _factory.TenantId;
        var created = await scope.ServiceProvider.GetRequiredService<IApiTokenService>()
            .Create(new CreateApiTokenModel { Name = name, NeverExpires = neverExpires, IntegrationClientId = _factory.DefaultClientId });
        return (created.Token, created.ApiToken.Id);
    }

    // ---------- ping ----------

    [Fact]
    public async Task Ping_NoToken_Returns401WithNoBody()
        => await AssertBodilessUnauthorized(await Get(PingUrl, null));

    [Theory]
    [InlineData("garbage")]
    [InlineData("hh_")]
    [InlineData("hh_definitely-not-issued")]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ4In0.c2ln")]
    public async Task Ping_UnknownOrMalformedToken_Returns401(string token)
        => await AssertBodilessUnauthorized(await Get(PingUrl, token));

    [Fact]
    public async Task Ping_OverlongToken_Returns401()
        => await AssertBodilessUnauthorized(await Get(PingUrl, new string('a', 5000)));

    [Fact]
    public async Task Ping_ValidTokenWithTheWrongAuthorizationScheme_Returns401()
    {
        var (token, _) = await CreateThroughTheService();

        await AssertBodilessUnauthorized(await Send(PingUrl, token, scheme: "Basic"));
        await AssertBodilessUnauthorized(await _client.GetAsync($"{PingUrl}?access_token={token}"));
    }

    [Fact]
    public async Task Ping_ExpiredToken_Returns401()
    {
        _factory.InsertToken("hh_expired-token", _factory.TenantId, DateTime.UtcNow.AddMinutes(-1));

        await AssertBodilessUnauthorized(await Get(PingUrl, "hh_expired-token"));
    }

    [Fact]
    public async Task Ping_RevokedToken_Returns401_AsSoonAsItIsDeleted_EvenAfterItWasCached()
    {
        var (token, id) = await CreateThroughTheService("revocable", neverExpires: true);
        Assert.Equal(HttpStatusCode.OK, (await Get(PingUrl, token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Get(PingUrl, token)).StatusCode); // now served from the cache

        using (var scope = _factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IUserContextService>().TenantId = _factory.TenantId;
            await scope.ServiceProvider.GetRequiredService<IApiTokenService>().Delete(id);
        }

        await AssertBodilessUnauthorized(await Get(PingUrl, token));
    }

    [Fact]
    public async Task Ping_StaffJwt_Returns401_EvenWithARealSignedStaffToken()
    {
        var staff = new TokenService(Jwt).CreateToken(Guid.NewGuid(), "admin@test.local").AccessToken;

        await AssertBodilessUnauthorized(await Get(PingUrl, staff));
    }

    [Fact]
    public async Task Ping_CandidateJwt_Returns401()
    {
        var candidate = new CandidateTokenService(Jwt).CreateToken(_factory.TenantId, "acme", "jane@example.com").AccessToken;

        await AssertBodilessUnauthorized(await Get(PingUrl, candidate));
    }

    [Fact]
    public async Task Ping_ValidToken_Returns200WithTheNameAndExpiry()
    {
        var (token, _) = await CreateThroughTheService("Board A");

        var response = await Get(PingUrl, token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(["clientName", "clientSlug", "tokenExpiresAt", "tokenName"], document.RootElement.EnumerateObject().Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray());
        Assert.Equal("Board A", document.RootElement.GetProperty("tokenName").GetString());
        Assert.Equal("Board A", document.RootElement.GetProperty("clientName").GetString());
        Assert.Equal("board-a", document.RootElement.GetProperty("clientSlug").GetString());
        // The service's default lifetime is one year.
        Assert.Equal(DateTime.UtcNow.AddYears(1), document.RootElement.GetProperty("tokenExpiresAt").GetDateTime().ToUniversalTime(), TimeSpan.FromDays(2));
    }

    [Fact]
    public async Task Ping_NeverExpiringToken_ReturnsANullExpiry()
    {
        var (token, _) = await CreateThroughTheService("forever", neverExpires: true);

        using var document = JsonDocument.Parse(await (await Get(PingUrl, token)).Content.ReadAsStringAsync());

        Assert.Equal("forever", document.RootElement.GetProperty("tokenName").GetString());
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("tokenExpiresAt").ValueKind);
    }

    [Fact]
    public async Task Ping_TheSameTokenRepeatedly_KeepsWorking_ServedFromTheCache()
    {
        var (token, _) = await CreateThroughTheService();

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.OK, (await Get(PingUrl, token)).StatusCode);
    }

    // ---------- the middleware's context ----------

    [Fact]
    public async Task Probe_ValidToken_ResolvesTheTokensTenant_WithNoUser_AndOnlyTheApiClaims()
    {
        var tenantA = Guid.NewGuid();
        var id = _factory.InsertToken("hh_probe-token-a", tenantA, null, name: "probe A", integrationClientId: _factory.DefaultClientId);

        var response = await Get(ProbeUrl, "hh_probe-token-a");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ProbeResult>();
        Assert.NotNull(body);
        Assert.Equal(id, body.TokenId);
        Assert.Equal(tenantA, body.TokenTenantId);
        Assert.Equal("probe A", body.Name);
        Assert.True(body.HasToken);
        Assert.Equal(tenantA, body.UserTenantId);
        Assert.False(body.HasUserValue);
        Assert.Equal(Guid.Empty, body.UserId);
        Assert.Equal(
            ["hirehub_api_token_client", "hirehub_api_token_id", "hirehub_api_token_name", "hirehub_api_token_tenant", "token_use"],
            body.ClaimTypes);
        Assert.True(body.Client.HasClient);
        Assert.Equal(_factory.DefaultClientId, body.Client.ClientId);
        Assert.Equal(id, body.Client.TokenId);
    }

    [Fact]
    public async Task Probe_TokensOfTwoTenants_EachResolveTheirOwnTenant()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        _factory.InsertToken("hh_probe-two-a", tenantA, null, integrationClientId: _factory.DefaultClientId);
        _factory.InsertToken("hh_probe-two-b", tenantB, null, integrationClientId: _factory.DefaultClientId);

        var a = await (await Get(ProbeUrl, "hh_probe-two-a")).Content.ReadFromJsonAsync<ProbeResult>();
        var b = await (await Get(ProbeUrl, "hh_probe-two-b")).Content.ReadFromJsonAsync<ProbeResult>();

        Assert.Equal(tenantA, a!.UserTenantId);
        Assert.Equal(tenantB, b!.UserTenantId);
    }

    [Fact]
    public async Task EveryPathUnderApi_RequiresAToken_EvenOneThatMatchesNoEndpoint()
        => await AssertBodilessUnauthorized(await Get("api/v1/no-such-endpoint", null));
}
