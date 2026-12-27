using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.DataStorage.Domain.Types;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntityTenant = Nullref.HireHub.DataStorage.AdminDataContext.Entity.Tenant;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>DEMO ONLY: <c>GET auth/candidate/demo-accounts</c> and <c>POST auth/candidate/demo-login</c> (sign a sample candidate in with no email and no code),
/// answering a bare 404 unless <c>DemoSite:CandidateLinksEnabled</c> is true.</summary>
public class CandidateDemoAccountEndpointTests : IDisposable
{
    private const string Slug = "acme";

    private readonly MobileApiFactory _factory;
    private readonly HttpClient _client;
    private readonly Guid _annId;

    public CandidateDemoAccountEndpointTests() : this(enabled: true)
    {
    }

    private CandidateDemoAccountEndpointTests(bool enabled)
    {
        _factory = new MobileApiFactory();
        _factory.ExtraSettings["DemoSite:CandidateLinksEnabled"] = enabled ? "true" : "false";
        _client = _factory.CreateClient();
        _annId = Seed(_factory);
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
        GC.SuppressFinalize(this);
    }

    private static Guid Seed(MobileApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var admin = scope.ServiceProvider.GetRequiredService<AdminDataContextType>();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();

        admin.Tenant.Add(new AdminEntityTenant(factory.TenantId) { Name = "Acme Staffing", Slug = Slug, IsCreated = true });
        admin.Tenant.Add(new AdminEntityTenant(factory.OtherTenantId) { Name = "Other Agency", Slug = "other", IsCreated = true });
        var pipeline = new TenantEntity.Pipeline { Name = "Default" };
        tenant.Pipeline.Add(pipeline);
        var job = new TenantEntity.Job { Title = "Night-shift RN", PipelineId = pipeline.Id };
        tenant.Job.Add(job);
        var stages = new Dictionary<string, TenantEntity.PipelineStage>();
        var ordinal = 0;
        foreach (var name in new[] { "Applied", "Interview", "Offer" })
        {
            var stage = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = name, Ordinal = ordinal++, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
            tenant.PipelineStage.Add(stage);
            stages[name] = stage;
        }

        Guid ann = Guid.Empty;
        foreach (var (first, email, stage) in new[] { ("Ann", "ann@example.com", "Interview"), ("Bo", "bo@example.com", "Applied"), ("Cy", "cy@example.com", "Offer") })
        {
            var candidate = new TenantEntity.Candidate { FirstName = first, LastName = "Demo", Email = email };
            tenant.Candidate.Add(candidate);
            tenant.Ticket.Add(new TenantEntity.Ticket
            {
                Title = $"{first} ticket",
                CandidateId = candidate.Id,
                JobId = job.Id,
                CurrentStageId = stages[stage].Id,
                CurrentStageEnteredAt = DateTime.UtcNow,
                PortalToken = Guid.NewGuid().ToString("N"),
            });
            if (first == "Ann")
                ann = candidate.Id;
        }

        tenant.SaveChanges();
        admin.SaveChanges();
        return ann;
    }

    private static object Device(string deviceId = "phone-1") => new { deviceId, platform = "Ios", appVersion = "1.0.0", deviceName = "Demo iPhone" };

    private Task<HttpResponseMessage> Accounts(string slug = Slug, HttpClient? client = null)
        => (client ?? _client).GetAsync($"api/v1/auth/candidate/demo-accounts?tenantSlug={slug}");

    private Task<HttpResponseMessage> DemoLogin(string key, string slug = Slug, HttpClient? client = null)
        => (client ?? _client).PostAsJsonAsync("api/v1/auth/candidate/demo-login", new { tenantSlug = slug, key, device = Device() });

    [Fact]
    public async Task DemoAccounts_WhenTheSwitchIsOff_AreA404_AndSoIsDemoLogin()
    {
        using var off = new CandidateDemoAccountEndpointTests(enabled: false);

        Assert.Equal(HttpStatusCode.NotFound, (await off.Accounts()).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await off.DemoLogin(off._annId.ToString("N"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await off.Accounts("other")).StatusCode);
    }

    [Fact]
    public async Task DemoAccounts_WhenTheSwitchIsNotConfigured_AreA404()
    {
        using var factory = new MobileApiFactory();
        var annId = Seed(factory);
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await Accounts(client: client)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DemoLogin(annId.ToString("N"), client: client)).StatusCode);
    }

    [Fact]
    public async Task DemoAccounts_Enabled_ListsSampleCandidatesWithoutAnyEmail()
    {
        var response = await Accounts();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("@", body);
        Assert.DoesNotContain("example.com", body);
        using var json = JsonDocument.Parse(body);
        var items = json.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(3, items.Count);
        var ann = items.Single(x => x.GetProperty("displayName").GetString() == "Ann Demo");
        Assert.Equal(_annId.ToString("N"), ann.GetProperty("key").GetString());
        Assert.Equal("Applied to Night-shift RN — Interview", ann.GetProperty("headline").GetString());
        Assert.All(items, x => Assert.Equal(3, x.EnumerateObject().Count()));
    }

    [Fact]
    public async Task DemoAccounts_AnUnknownAgencyOrNoSlug_IsA404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Accounts("no-such-agency")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("api/v1/auth/candidate/demo-accounts")).StatusCode);
    }

    [Fact]
    public async Task DemoLogin_SignsTheCandidateIn_WithAWorkingSession_AndTheSameShapeAsVerifyCode()
    {
        var response = await DemoLogin(_annId.ToString("N"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.StartsWith($"{Slug}.", root.GetProperty("refreshToken").GetString());
        Assert.Equal(Slug, root.GetProperty("tenantSlug").GetString());
        Assert.Equal("Acme Staffing", root.GetProperty("tenantName").GetString());
        Assert.Equal("ann@example.com", root.GetProperty("email").GetString());
        Assert.True(root.GetProperty("accessTokenExpiresAtUtc").GetDateTime() > DateTime.UtcNow.AddMinutes(55));
        Assert.True(root.GetProperty("refreshTokenExpiresAtUtc").GetDateTime() > DateTime.UtcNow.AddDays(89));
        Assert.Empty(_factory.Emails.Sent);

        var accessToken = root.GetProperty("accessToken").GetString();
        var sessions = await Send(HttpMethod.Get, "api/v1/candidate/sessions", accessToken);
        Assert.Equal(HttpStatusCode.OK, sessions.StatusCode);
        using var list = JsonDocument.Parse(await sessions.Content.ReadAsStringAsync());
        var device = Assert.Single(list.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("phone-1", device.GetProperty("deviceId").GetString());
        Assert.True(device.GetProperty("isCurrent").GetBoolean());

        // Refresh rotates like any other candidate session.
        var refreshed = await _client.PostAsJsonAsync("api/v1/auth/refresh", new { refreshToken = root.GetProperty("refreshToken").GetString() });
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
    }

    [Fact]
    public async Task DemoLogin_UnknownKeyOrAnotherAgenciesKey_IsABare404()
    {
        var unknownKey = await DemoLogin(Guid.NewGuid().ToString("N"));
        var garbageKey = await DemoLogin("not-a-key");
        var wrongTenant = await DemoLogin(_annId.ToString("N"), "other");
        var unknownTenant = await DemoLogin(_annId.ToString("N"), "no-such-agency");

        foreach (var response in new[] { unknownKey, garbageKey, wrongTenant, unknownTenant })
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(await Body(unknownKey), await Body(wrongTenant));
        Assert.Equal(await Body(unknownKey), await Body(unknownTenant));
    }

    private static async Task<string> Body(HttpResponseMessage response)
        => System.Text.RegularExpressions.Regex.Replace(await response.Content.ReadAsStringAsync(), "\"traceId\":\"[^\"]*\"", string.Empty);

    private async Task<HttpResponseMessage> Send(HttpMethod method, string url, string? accessToken)
    {
        var request = new HttpRequestMessage(method, url);
        if (accessToken != null)
            request.Headers.Authorization = new("Bearer", accessToken);
        return await _client.SendAsync(request);
    }
}
