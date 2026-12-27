using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Nullref.Common.ModelBases;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.RestApi.ServiceInstallers;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Real mediator, real services and the real staff JWT scheme as default, exactly like
/// <see cref="CandidateHubRealAuthFactory"/> - a separate type so this class fixture gets its own
/// host, databases, API-token cache and rate-limit counters.</summary>
public class ApiTokenRealAuthFactory : CandidateHubRealAuthFactory
{
}

/// <summary>
/// Chunk 45 admin endpoints and the RestApi side of the API-token isolation, end to end against
/// the real pipeline (in-memory databases). Chunk 46a moved machine authentication (the ApiToken
/// scheme, its middleware and the ping endpoint) into the IntegrationApi host, so the "does the
/// token actually work" checks now live in Nullref.HireHub.IntegrationApi.Tests; here the token is
/// checked in the Admin database, and the RestApi is proven to reject it everywhere.
/// </summary>
public class ApiTokenControllerIT : IClassFixture<ApiTokenRealAuthFactory>
{
    private const string AdminUrl = "api/v1/api-tokens";
    private const string OldMachinePingUrl = "api/v1/machine/ping";

    private readonly ApiTokenRealAuthFactory _factory;
    private readonly HttpClient _client;
    private readonly JwtSettings _settings;
    private readonly Guid _clientId;

    public ApiTokenControllerIT(ApiTokenRealAuthFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _settings = factory.Services.GetRequiredService<JwtSettings>();
        _clientId = SeedClient(factory, "token-client", "Token Client");
    }

    private static readonly object SeedLock = new();

    /// <summary>Inserts (once per factory) the integration client the created tokens are bound to; a new token
    /// cannot be created without one (Chunk 46b).</summary>
    internal static Guid SeedClient(CustomWebApplicationFactory factory, string slug, string name)
    {
        lock (SeedLock)
        {
            using var context = TenantDataContextType.Create(factory.TenantOptions, factory.TenantId);
            var existing = context.IntegrationClient.FirstOrDefault(x => x.Slug == slug);
            if (existing != null)
                return existing.Id;

            var client = new TenantEntity.IntegrationClient { Name = name, Slug = slug, SourceLabel = name };
            context.IntegrationClient.Add(client);
            context.SaveChanges();
            return client.Id;
        }
    }

    private string StaffToken(params PermissionConstants[] permissions)
    {
        var userId = _factory.Services.GetRequiredService<TestUserProvisioner>().GetOrCreateUserId(permissions);
        var staffSettings = new JwtSettings
        {
            Issuer = _settings.Issuer,
            Audience = _settings.Audience,
            SigningKey = string.IsNullOrEmpty(_settings.SigningKey) ? JwtValidationParametersFactory.DevelopmentStaffSigningKey : _settings.SigningKey,
        };
        return new TokenService(staffSettings).CreateToken(userId, $"{userId}@test.local").AccessToken;
    }

    private string Admin() => StaffToken(PermissionConstants.ManageCompanySettings);

    private Task<HttpResponseMessage> Send(HttpMethod method, string url, string? bearer, object? body = null, string scheme = "Bearer")
    {
        var request = new HttpRequestMessage(method, url);
        if (bearer != null)
            request.Headers.Authorization = new AuthenticationHeaderValue(scheme, bearer);
        if (body != null)
            request.Content = JsonContent.Create(body);
        return _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> Get(string url, string? bearer) => Send(HttpMethod.Get, url, bearer);

    /// <summary>Creates a token through the real admin endpoint and returns its plaintext.</summary>
    private async Task<(string Token, JsonElement ApiToken)> CreateThroughTheApi(object? body = null)
    {
        var response = await Send(HttpMethod.Post, AdminUrl, Admin(), body ?? new { name = "NorthwindTherapy feed", neverExpires = false, integrationClientId = _clientId });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (document.RootElement.GetProperty("token").GetString()!, document.RootElement.GetProperty("apiToken").Clone());
    }

    private bool TokenRowExists(string plaintext)
    {
        using var admin = AdminDataContextType.Create(_factory.AdminOptions);
        return admin.ApiToken.Any(x => x.TokenHash == ApiTokenHasher.Hash(plaintext));
    }

    private Guid InsertToken(string plaintext, Guid tenantId, DateTime? expiresAt, string name = "inserted")
    {
        using var admin = AdminDataContextType.Create(_factory.AdminOptions);
        var row = new AdminEntity.ApiToken { TenantId = tenantId, Name = name, TokenHash = ApiTokenHasher.Hash(plaintext), ExpiresAt = expiresAt };
        admin.ApiToken.Add(row);
        admin.SaveChanges();
        return row.Id;
    }

    // ---------- the admin endpoints ----------

    [Fact]
    public async Task Create_ReturnsThePlaintextOnce_AndTheTokenThenWorks()
    {
        var (token, apiToken) = await CreateThroughTheApi();

        Assert.StartsWith("hh_", token);
        Assert.Equal("NorthwindTherapy feed", apiToken.GetProperty("name").GetString());
        Assert.False(apiToken.GetProperty("isExpired").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, apiToken.GetProperty("expiresAt").ValueKind);

        Assert.True(TokenRowExists(token));

        // ...and the list never shows it again, nor its hash.
        var listResponse = await Get(AdminUrl, Admin());
        var text = await listResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        Assert.DoesNotContain(token, text);
        Assert.DoesNotContain(ApiTokenHasher.Hash(token), text);
        using var document = JsonDocument.Parse(text);
        var item = document.RootElement.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetString() == apiToken.GetProperty("id").GetString());
        Assert.Equal(
            ["createdAt", "createdBy", "description", "expiresAt", "id", "integrationClientId", "integrationClientName", "isExpired", "lastUsedAt", "name"],
            item.EnumerateObject().Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task Create_NeverExpires_ReturnsNullExpiry_AndTheTokenIsStored()
    {
        var (token, apiToken) = await CreateThroughTheApi(new { name = "forever", neverExpires = true, integrationClientId = _clientId });

        Assert.Equal(JsonValueKind.Null, apiToken.GetProperty("expiresAt").ValueKind);
        using var admin = AdminDataContextType.Create(_factory.AdminOptions);
        var row = admin.ApiToken.Single(x => x.TokenHash == ApiTokenHasher.Hash(token));
        Assert.Equal("forever", row.Name);
        Assert.Null(row.ExpiresAt);
    }

    [Fact]
    public async Task Create_WithADateAndDescription_StoresBoth()
    {
        var when = DateTime.UtcNow.AddDays(20);

        var (_, apiToken) = await CreateThroughTheApi(new { name = "dated", description = "nightly import", expiresAt = when, neverExpires = false, integrationClientId = _clientId });

        Assert.Equal("nightly import", apiToken.GetProperty("description").GetString());
        Assert.Equal(when, apiToken.GetProperty("expiresAt").GetDateTime().ToUniversalTime(), TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData("{\"name\":\"\",\"neverExpires\":false}")]
    [InlineData("{\"name\":\"   \",\"neverExpires\":false}")]
    public async Task Create_InvalidName_Returns400(string json)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, AdminUrl) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Admin());

        // MVC's automatic model validation (the [ApiController] behaviour every endpoint shares) answers
        // 400 before the service is reached; the service's own Validate() -> 422 is the backstop.
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Create_ExpiryInThePast_Returns400()
    {
        var response = await Send(HttpMethod.Post, AdminUrl, Admin(), new { name = "late", expiresAt = DateTime.UtcNow.AddDays(-1), neverExpires = false, integrationClientId = _clientId });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Delete_RemovesTheTokenRow_ThenIsNotFound()
    {
        // That a deleted token stops working immediately (cache eviction) is proven end to end against
        // the machine host in Nullref.HireHub.IntegrationApi.Tests.
        var (token, apiToken) = await CreateThroughTheApi();
        var id = apiToken.GetProperty("id").GetString();
        Assert.True(TokenRowExists(token));

        var deleted = await Send(HttpMethod.Delete, $"{AdminUrl}/{id}", Admin());

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.False(TokenRowExists(token));
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Delete, $"{AdminUrl}/{id}", Admin())).StatusCode);
    }

    [Fact]
    public async Task Delete_UnknownId_Returns404()
        => Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Delete, $"{AdminUrl}/{Guid.NewGuid()}", Admin())).StatusCode);

    [Fact]
    public async Task Delete_AnotherTenantsToken_Returns404AndLeavesItInPlace()
    {
        var plaintext = "hh_other-tenant-token";
        var id = InsertToken(plaintext, Guid.NewGuid(), null);

        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Delete, $"{AdminUrl}/{id}", Admin())).StatusCode);
        Assert.True(TokenRowExists(plaintext));
    }

    [Fact]
    public async Task List_ShowsOnlyTheCallersTenant()
    {
        InsertToken("hh_someone-elses", Guid.NewGuid(), null, name: "someone elses");
        await CreateThroughTheApi(new { name = "mine", neverExpires = true, integrationClientId = _clientId });

        var text = await (await Get(AdminUrl, Admin())).Content.ReadAsStringAsync();

        Assert.Contains("\"mine\"", text);
        Assert.DoesNotContain("someone elses", text);
    }

    [Fact]
    public async Task AdminEndpoints_WithoutTheManageCompanySettingsPermission_Return403()
    {
        var noPermission = StaffToken();
        var otherPermission = StaffToken(PermissionConstants.ManageRoles);

        foreach (var token in new[] { noPermission, otherPermission })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await Get(AdminUrl, token)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, AdminUrl, token, new { name = "x", neverExpires = true, integrationClientId = _clientId })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Delete, $"{AdminUrl}/{Guid.NewGuid()}", token)).StatusCode);
        }
    }

    [Fact]
    public async Task AdminEndpoints_WithoutAToken_Return401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(AdminUrl, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, AdminUrl, null, new { name = "x", neverExpires = true, integrationClientId = _clientId })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Delete, $"{AdminUrl}/{Guid.NewGuid()}", null)).StatusCode);
    }

    // ---------- Chunk 46b: a token is bound to an integration client ----------

    [Fact]
    public async Task Create_BindsTheTokenToTheClient_AndListShowsTheClientName()
    {
        var (token, apiToken) = await CreateThroughTheApi();

        Assert.Equal(_clientId.ToString(), apiToken.GetProperty("integrationClientId").GetString());
        Assert.Equal("Token Client", apiToken.GetProperty("integrationClientName").GetString());
        using var admin = AdminDataContextType.Create(_factory.AdminOptions);
        Assert.Equal(_clientId, admin.ApiToken.Single(x => x.TokenHash == ApiTokenHasher.Hash(token)).IntegrationClientId);

        using var document = JsonDocument.Parse(await (await Get(AdminUrl, Admin())).Content.ReadAsStringAsync());
        var item = document.RootElement.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetString() == apiToken.GetProperty("id").GetString());
        Assert.Equal("Token Client", item.GetProperty("integrationClientName").GetString());
    }

    [Fact]
    public async Task Create_WithoutAClient_Returns400()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, AdminUrl, Admin(), new { name = "no client", neverExpires = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, AdminUrl, Admin(), new { name = "empty client", neverExpires = true, integrationClientId = Guid.Empty })).StatusCode);
    }

    [Fact]
    public async Task Create_WithAnUnknownClient_Returns422_AndStoresNothing()
    {
        var response = await Send(HttpMethod.Post, AdminUrl, Admin(), new { name = "ghost client", neverExpires = true, integrationClientId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var admin = AdminDataContextType.Create(_factory.AdminOptions);
        Assert.DoesNotContain(admin.ApiToken, x => x.Name == "ghost client");
    }

    [Fact]
    public async Task List_ALegacyUnboundToken_HasNullClientFields()
    {
        InsertToken("hh_legacy-listed", _factory.TenantId, null, name: "legacy listed");

        using var document = JsonDocument.Parse(await (await Get(AdminUrl, Admin())).Content.ReadAsStringAsync());
        var item = document.RootElement.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("name").GetString() == "legacy listed");

        Assert.Equal(JsonValueKind.Null, item.GetProperty("integrationClientId").ValueKind);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("integrationClientName").ValueKind);
    }

    // ---------- the machine routes are gone from the RestApi ----------

    [Fact]
    public async Task TheOldMachineRoute_IsGone_ForEveryKindOfCaller()
    {
        var (token, _) = await CreateThroughTheApi(new { name = "old route", neverExpires = true, integrationClientId = _clientId });

        // Not 401: there is no endpoint (and no authentication scheme) left to answer it.
        Assert.Equal(HttpStatusCode.NotFound, (await Get(OldMachinePingUrl, token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(OldMachinePingUrl, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(OldMachinePingUrl, StaffToken(Enum.GetValues<PermissionConstants>()))).StatusCode);
    }

    // ---------- the token on the staff and candidate pipelines ----------

    [Fact]
    public async Task ApiToken_OnStaffEndpoints_IsRejected()
    {
        var (token, _) = await CreateThroughTheApi(new { name = "not staff", neverExpires = true, integrationClientId = _clientId });

        foreach (var url in new[] { "api/v1/roles", "api/v1/users/me", "api/v1/tickets", "api/v1/candidates", AdminUrl })
            Assert.Equal(HttpStatusCode.Unauthorized, (await Get(url, token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, AdminUrl, token, new { name = "escalate", neverExpires = true })).StatusCode);
    }

    [Theory]
    [InlineData("api/v1/candidate/me")]
    [InlineData("api/v1/candidate/applications")]
    public async Task ApiToken_OnCandidateEndpoints_Returns401(string url)
    {
        var (token, _) = await CreateThroughTheApi(new { name = "not a candidate", neverExpires = true, integrationClientId = _clientId });

        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(url, token)).StatusCode);
    }

    [Fact]
    public async Task StaffEndpoints_StillAcceptARealStaffToken_SoTheRejectionsAboveAreAboutTheApiToken()
        => Assert.Equal(HttpStatusCode.OK, (await Get("api/v1/roles", StaffToken(PermissionConstants.ManageRoles))).StatusCode);

    // ---------- registration ----------

    [Fact]
    public async Task ApiTokenScheme_IsNotRegisteredInTheRestApiAtAll()
    {
        var provider = _factory.Services.GetRequiredService<IAuthenticationSchemeProvider>();

        Assert.Null(await provider.GetSchemeAsync(ApiTokenAuthDefaults.Scheme));
        Assert.DoesNotContain(await provider.GetAllSchemesAsync(), x => x.Name == ApiTokenAuthDefaults.Scheme);
        Assert.Equal("Bearer", (await provider.GetDefaultAuthenticateSchemeAsync())!.Name);
        Assert.Equal("Bearer", (await provider.GetDefaultChallengeSchemeAsync())!.Name);
        Assert.Equal("Bearer", (await provider.GetDefaultForbidSchemeAsync())!.Name);
        Assert.Equal("Bearer", (await provider.GetDefaultSignInSchemeAsync())!.Name);
    }

    [Fact]
    public void TheApiTokenContextIsNotRegisteredInTheRestApi()
        => Assert.Null(_factory.Services.CreateScope().ServiceProvider.GetService<IApiTokenContextService>());
}
