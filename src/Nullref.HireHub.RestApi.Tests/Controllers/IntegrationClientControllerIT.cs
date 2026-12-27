using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.RestApi.ServiceInstallers;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>A separate type so this class fixture gets its own host, databases and rate-limit counters (see
/// <see cref="ApiTokenRealAuthFactory"/>).</summary>
public class IntegrationClientRealAuthFactory : CandidateHubRealAuthFactory
{
}

/// <summary>
/// Chunk 46b staff admin endpoints for integration clients, end to end against the real pipeline (real staff JWT scheme,
/// real mediator and services, in-memory databases): 401 anonymous, 403 without ManageCompanySettings, CRUD, 409 on a
/// duplicate slug, 404 on an unknown id, 422 on invalid defaults, and the tokens / last-seen the Admin database supplies.
/// </summary>
public class IntegrationClientControllerIT : IClassFixture<IntegrationClientRealAuthFactory>
{
    private const string Url = "api/v1/integration-clients";

    private readonly IntegrationClientRealAuthFactory _factory;
    private readonly HttpClient _client;
    private readonly JwtSettings _settings;

    public IntegrationClientControllerIT(IntegrationClientRealAuthFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _settings = factory.Services.GetRequiredService<JwtSettings>();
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

    private Task<HttpResponseMessage> Send(HttpMethod method, string url, string? bearer, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (bearer != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        if (body != null)
            request.Content = JsonContent.Create(body);
        return _client.SendAsync(request);
    }

    private static string Slug() => "client-" + Guid.NewGuid().ToString("N")[..12];

    private async Task<JsonElement> CreateClient(object? body = null)
    {
        var response = await Send(HttpMethod.Post, Url, Admin(), body ?? new { name = "Northwind Therapy Partners", slug = Slug(), sourceLabel = "Northwind Therapy" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private Guid DefaultPipelineId()
    {
        using var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
        return context.Pipeline.Single(x => x.IsDefault).Id;
    }

    // ---------- create / list ----------

    [Fact]
    public async Task Create_ReturnsTheClient_WithItsWireShape()
    {
        var slug = Slug();

        var created = await CreateClient(new { name = "  Northwind  ", slug, sourceLabel = "Northwind Board", description = "d" });

        Assert.Equal("Northwind", created.GetProperty("name").GetString());
        Assert.Equal(slug, created.GetProperty("slug").GetString());
        Assert.Equal("Northwind Board", created.GetProperty("sourceLabel").GetString());
        Assert.True(created.GetProperty("isActive").GetBoolean());
        Assert.Equal("d", created.GetProperty("description").GetString());
        Assert.Equal(JsonValueKind.Array, created.GetProperty("tokens").ValueKind);
        Assert.Equal(0, created.GetProperty("tokens").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, created.GetProperty("lastSeenAt").ValueKind);
        Assert.Equal(
            ["canManageUsers", "canReadPostings", "createdAt", "defaultPipelineId", "defaultPipelineName", "defaultRecruiterName", "defaultRecruiterUserId", "defaultUserRoleId", "defaultUserRoleName", "description", "id", "isActive", "lastSeenAt", "linkExistingUsers", "name", "sendUserInvites", "slug", "sourceLabel", "tokens", "userRoleMapping"],
            created.EnumerateObject().Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task Create_WithPipelineAndRecruiter_ResolvesTheirNames()
    {
        var recruiter = _factory.Services.GetRequiredService<TestUserProvisioner>().GetOrCreateUserId([PermissionConstants.ManageCompanySettings]);

        var created = await CreateClient(new { name = "n", slug = Slug(), sourceLabel = "s", defaultPipelineId = DefaultPipelineId(), defaultRecruiterUserId = recruiter });

        Assert.Equal(DefaultPipelineId().ToString(), created.GetProperty("defaultPipelineId").GetString());
        Assert.False(string.IsNullOrWhiteSpace(created.GetProperty("defaultPipelineName").GetString()));
        Assert.Equal(recruiter.ToString(), created.GetProperty("defaultRecruiterUserId").GetString());
        Assert.False(string.IsNullOrWhiteSpace(created.GetProperty("defaultRecruiterName").GetString()));
    }

    [Fact]
    public async Task List_ContainsTheCreatedClient_WithItsTokensAndLastSeen()
    {
        var created = await CreateClient();
        var id = created.GetProperty("id").GetGuid();
        var lastUsed = DateTime.UtcNow.AddMinutes(-7);
        using (var admin = AdminDataContextType.Create(_factory.AdminOptions))
        {
            admin.ApiToken.Add(new AdminEntity.ApiToken { TenantId = _factory.TenantId, Name = "board prod", TokenHash = ApiTokenHasher.Hash("hh_" + Guid.NewGuid()), IntegrationClientId = id, LastUsedAt = lastUsed });
            await admin.SaveChangesAsync();
        }

        var response = await Send(HttpMethod.Get, Url, Admin());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = document.RootElement.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
        var token = Assert.Single(item.GetProperty("tokens").EnumerateArray());
        Assert.Equal("board prod", token.GetProperty("name").GetString());
        Assert.False(token.GetProperty("isExpired").GetBoolean());
        Assert.Equal(lastUsed, item.GetProperty("lastSeenAt").GetDateTime().ToUniversalTime(), TimeSpan.FromSeconds(1));
        Assert.Equal(
            ["expiresAt", "id", "isExpired", "lastUsedAt", "name"],
            token.EnumerateObject().Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task Create_DuplicateSlug_Returns409_WithTheStableCode()
    {
        var slug = Slug();
        await CreateClient(new { name = "first", slug, sourceLabel = "s" });

        var response = await Send(HttpMethod.Post, Url, Admin(), new { name = "second", slug, sourceLabel = "s" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("slug_taken", document.RootElement.GetProperty("code").GetString());
        Assert.Equal(409, document.RootElement.GetProperty("status").GetInt32());
    }

    [Theory]
    [InlineData("Not A Slug")]
    [InlineData("UPPER")]
    [InlineData("-lead")]
    [InlineData("double--dash")]
    public async Task Create_InvalidSlug_Returns400(string slug)
        => Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, Url, Admin(), new { name = "n", slug, sourceLabel = "s" })).StatusCode);

    [Theory]
    [InlineData("", "s")]
    [InlineData("n", "   ")]
    public async Task Create_MissingNameOrSourceLabel_Returns400(string name, string label)
        => Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, Url, Admin(), new { name, slug = Slug(), sourceLabel = label })).StatusCode);

    [Fact]
    public async Task Create_UnknownPipelineOrRecruiter_Returns422()
    {
        var pipeline = await Send(HttpMethod.Post, Url, Admin(), new { name = "n", slug = Slug(), sourceLabel = "s", defaultPipelineId = Guid.NewGuid() });
        var recruiter = await Send(HttpMethod.Post, Url, Admin(), new { name = "n", slug = Slug(), sourceLabel = "s", defaultRecruiterUserId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, pipeline.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, recruiter.StatusCode);
    }

    // ---------- update ----------

    [Fact]
    public async Task Update_ChangesTheEditableFields_AndKeepsTheSlug()
    {
        var created = await CreateClient();
        var id = created.GetProperty("id").GetGuid();

        var response = await Send(HttpMethod.Put, $"{Url}/{id}", Admin(), new { name = "Renamed", sourceLabel = "New label", description = "new", slug = "ignored-slug" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Renamed", document.RootElement.GetProperty("name").GetString());
        Assert.Equal("New label", document.RootElement.GetProperty("sourceLabel").GetString());
        Assert.Equal(created.GetProperty("slug").GetString(), document.RootElement.GetProperty("slug").GetString());
    }

    [Fact]
    public async Task CanReadPostings_DefaultsToOff_CanBeSetOnCreate_AndToggledOnUpdate()
    {
        var off = await CreateClient();
        Assert.False(off.GetProperty("canReadPostings").GetBoolean());

        var on = await CreateClient(new { name = "Reader", slug = Slug(), sourceLabel = "Reader", canReadPostings = true });
        Assert.True(on.GetProperty("canReadPostings").GetBoolean());

        var id = off.GetProperty("id").GetGuid();
        var updated = await Send(HttpMethod.Put, $"{Url}/{id}", Admin(), new { name = "n", sourceLabel = "s", canReadPostings = true });
        using var document = JsonDocument.Parse(await updated.Content.ReadAsStringAsync());
        Assert.True(document.RootElement.GetProperty("canReadPostings").GetBoolean());
    }

    [Fact]
    public async Task Update_UnknownId_Returns404()
        => Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Put, $"{Url}/{Guid.NewGuid()}", Admin(), new { name = "n", sourceLabel = "s" })).StatusCode);

    [Fact]
    public async Task Update_InvalidBody_Returns400_AndUnknownDefaults422()
    {
        var id = (await CreateClient()).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Put, $"{Url}/{id}", Admin(), new { name = "", sourceLabel = "s" })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(HttpMethod.Put, $"{Url}/{id}", Admin(), new { name = "n", sourceLabel = "s", defaultPipelineId = Guid.NewGuid() })).StatusCode);
    }

    // ---------- deactivate / activate ----------

    [Fact]
    public async Task Deactivate_ThenActivate_AreIdempotent_AndReturnTheClient()
    {
        var id = (await CreateClient()).GetProperty("id").GetGuid();

        foreach (var (action, expected) in new[] { ("deactivate", false), ("deactivate", false), ("activate", true), ("activate", true) })
        {
            var response = await Send(HttpMethod.Post, $"{Url}/{id}/{action}", Admin());

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(id, document.RootElement.GetProperty("id").GetGuid());
            Assert.Equal(expected, document.RootElement.GetProperty("isActive").GetBoolean());
        }
    }

    [Theory]
    [InlineData("deactivate")]
    [InlineData("activate")]
    public async Task DeactivateAndActivate_UnknownId_Return404(string action)
        => Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, $"{Url}/{Guid.NewGuid()}/{action}", Admin())).StatusCode);

    [Fact]
    public async Task ThereIsNoDeleteEndpoint()
    {
        var id = (await CreateClient()).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await Send(HttpMethod.Delete, $"{Url}/{id}", Admin())).StatusCode);
    }

    // ---------- authorization ----------

    [Fact]
    public async Task EveryEndpoint_WithoutAToken_Returns401()
    {
        var id = Guid.NewGuid();
        var body = new { name = "n", slug = "x", sourceLabel = "s" };

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Get, Url, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, Url, null, body)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Put, $"{Url}/{id}", null, body)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, $"{Url}/{id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(HttpMethod.Post, $"{Url}/{id}/activate", null)).StatusCode);
    }

    [Fact]
    public async Task EveryEndpoint_WithoutManageCompanySettings_Returns403_AndChangesNothing()
    {
        var id = (await CreateClient()).GetProperty("id").GetGuid();
        var body = new { name = "hijacked", slug = Slug(), sourceLabel = "s" };

        foreach (var token in new[] { StaffToken(), StaffToken(PermissionConstants.ManageRoles) })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, Url, token)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, Url, token, body)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Put, $"{Url}/{id}", token, body)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"{Url}/{id}/deactivate", token)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Post, $"{Url}/{id}/activate", token)).StatusCode);
        }

        using var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
        var row = context.IntegrationClient.Single(x => x.Id == id);
        Assert.NotEqual("hijacked", row.Name);
        Assert.True(row.IsActive);
        Assert.DoesNotContain(context.IntegrationClient, x => x.Name == "hijacked");
    }

    [Fact]
    public async Task AnApiToken_IsRejectedOnTheStaffEndpoints()
    {
        // The integration-client admin surface is staff only: an API token is not a JWT and gets 401.
        var response = await Send(HttpMethod.Get, Url, "hh_" + Guid.NewGuid().ToString("N"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
