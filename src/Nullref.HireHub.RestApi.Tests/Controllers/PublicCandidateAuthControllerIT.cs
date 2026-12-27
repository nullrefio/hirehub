using System.Net;
using System.Net.Http.Headers;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// Unlike the other controller ITs, the candidate magic-link tests run against the REAL mediator and
/// services (in-memory databases), because what they prove — identical responses whatever the
/// email, a session token the CandidateBearer scheme really accepts — only exists end to end. Hosted
/// services stay removed (see CustomWebApplicationFactory), so request-link's queued work is
/// inspected on the dispatcher instead of being processed; the work itself is covered by
/// CandidateAuthServiceTests in Services.Core.Tests.
///
/// Every request to these routes counts against the per-IP "candidate-auth" limiter (10/min, and
/// the test host has a single client address), and each test class gets its own host, so each
/// class below stays under 10 rate-limited requests. Requests rejected before the limiter (unknown
/// slug) do not count.
/// </summary>
public class CandidateAuthRealServicesFactory : CandidateProbeFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IMediator>();
            services.AddTransient<IMediator, Mediator>();
        });
    }
}

internal static class CandidateAuthIT
{
    public const string Slug = "acme-candidate-auth";
    public const string BaseUrl = "api/v1/public/" + Slug + "/candidate-auth/";

    public static Guid EnsureTenant(CustomWebApplicationFactory factory, string slug = Slug)
    {
        using var context = AdminDataContextType.Create(factory.AdminOptions);
        var tenant = context.Tenant.FirstOrDefault(x => x.Slug == slug);
        if (tenant == null)
        {
            tenant = new AdminEntity.Tenant { Name = $"Acme {slug}", Slug = slug, IsCreated = true };
            context.Tenant.Add(tenant);
            context.SaveChanges();
        }

        return tenant.Id;
    }
}

public class PublicCandidateAuthRequestLinkIT : IClassFixture<CandidateAuthRealServicesFactory>
{
    private readonly CandidateAuthRealServicesFactory _factory;
    private readonly HttpClient _client;

    public PublicCandidateAuthRequestLinkIT(CandidateAuthRealServicesFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        CandidateAuthIT.EnsureTenant(factory);

        using var context = TenantDataContextType.Create(factory.TenantOptions, factory.TenantId);
        if (!context.Candidate.Any(x => x.Email == "known@example.com"))
        {
            context.Candidate.Add(new TenantEntity.Candidate { FirstName = "Kay", LastName = "Known", Email = "known@example.com" });
            context.SaveChanges();
        }
    }

    private Task<HttpResponseMessage> RequestLink(string email, string? slug = null)
        => _client.PostAsJsonAsync($"api/v1/public/{slug ?? CandidateAuthIT.Slug}/candidate-auth/request-link", new RequestCandidateLinkModel { Email = email });

    [Fact]
    public async Task RequestLink_UnknownAndKnownEmail_ReturnByteIdentical202WithoutAnyAuthHeader()
    {
        Assert.Null(_client.DefaultRequestHeaders.Authorization);

        var unknown = await RequestLink("nobody@example.com");
        var known = await RequestLink("known@example.com");

        Assert.Equal(HttpStatusCode.Accepted, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, known.StatusCode);
        Assert.Equal(await unknown.Content.ReadAsByteArrayAsync(), await known.Content.ReadAsByteArrayAsync());
        Assert.Equal(
            unknown.Headers.Concat(unknown.Content.Headers).Where(h => h.Key is not ("Date" or "Server")).Select(h => (h.Key, string.Join(",", h.Value))).OrderBy(h => h.Key),
            known.Headers.Concat(known.Content.Headers).Where(h => h.Key is not ("Date" or "Server")).Select(h => (h.Key, string.Join(",", h.Value))).OrderBy(h => h.Key));
    }

    [Fact]
    public async Task RequestLink_QueuesTheNormalizedEmailForTheBackgroundWorker()
    {
        var dispatcher = _factory.Services.GetRequiredService<ICandidateLinkDispatcher>();
        while (dispatcher.Reader.TryRead(out _)) { }
        var tenantId = CandidateAuthIT.EnsureTenant(_factory);

        var response = await RequestLink("  KNOWN@Example.com ");

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True(dispatcher.Reader.TryRead(out var queued));
        Assert.Equal(tenantId, queued!.TenantId);
        Assert.Equal("known@example.com", queued.EmailNormalized);
    }

    [Fact]
    public async Task RequestLink_MalformedEmail_Returns400()
    {
        var response = await RequestLink("not-an-email");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task RequestLink_UnknownTenantSlug_Returns404()
    {
        var response = await RequestLink("known@example.com", slug: "no-such-tenant");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

public class PublicCandidateAuthVerifyIT : IClassFixture<CandidateAuthRealServicesFactory>
{
    private readonly CandidateAuthRealServicesFactory _factory;
    private readonly HttpClient _client;

    public PublicCandidateAuthVerifyIT(CandidateAuthRealServicesFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        CandidateAuthIT.EnsureTenant(factory);
    }

    private void SeedToken(string token, DateTime expiresAt, DateTime? consumedAt = null)
    {
        using var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
        context.CandidateLoginToken.Add(new TenantEntity.CandidateLoginToken
        {
            EmailNormalized = "jane@example.com",
            TokenHash = CandidateLoginTokenHasher.Hash(token),
            CreatedAt = DateTime.UtcNow.AddMinutes(-1),
            ExpiresAt = expiresAt,
            ConsumedAt = consumedAt,
        });
        context.SaveChanges();
    }

    private Task<HttpResponseMessage> Verify(string token)
        => _client.PostAsJsonAsync(CandidateAuthIT.BaseUrl + "verify", new VerifyCandidateLinkModel { Token = token });

    [Fact]
    public async Task Verify_ValidToken_ReturnsASessionTheCandidateBearerSchemeAccepts_AndOnlyOnce()
    {
        var tenantId = CandidateAuthIT.EnsureTenant(_factory);
        SeedToken("good-token", DateTime.UtcNow.AddMinutes(10));

        var response = await Verify("good-token");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<CandidateSessionModel>();
        Assert.NotNull(session);
        Assert.Equal(CandidateAuthIT.Slug, session.TenantSlug);
        Assert.True(session.ExpiresAtUtc > DateTime.UtcNow);

        var probe = new HttpRequestMessage(HttpMethod.Get, "api/v1/candidate/probe");
        probe.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        var probeResponse = await _client.SendAsync(probe);
        Assert.Equal(HttpStatusCode.OK, probeResponse.StatusCode);
        var body = await probeResponse.Content.ReadFromJsonAsync<CandidateProbeResult>();
        Assert.Equal("jane@example.com", body!.Email);
        Assert.Equal(tenantId, body.CandidateTenantId);
        Assert.Equal(CandidateAuthIT.Slug, body.Slug);
        Assert.False(body.HasUserValue);

        var second = await Verify("good-token");
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    [Fact]
    public async Task Verify_EveryFailureIsTheSameBare400()
    {
        SeedToken("expired-token", DateTime.UtcNow.AddMinutes(-1));
        SeedToken("used-token", DateTime.UtcNow.AddMinutes(10), consumedAt: DateTime.UtcNow.AddSeconds(-30));

        var responses = new[]
        {
            await Verify("expired-token"),
            await Verify("used-token"),
            await Verify("garbage"),
        };

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
        var bodies = new List<string>();
        foreach (var response in responses)
            bodies.Add(System.Text.RegularExpressions.Regex.Replace(await response.Content.ReadAsStringAsync(), "\"traceId\":\"[^\"]*\"", string.Empty));
        Assert.Single(bodies.Distinct());
    }

    [Fact]
    public async Task Verify_UnknownTenantSlug_Returns404()
    {
        var response = await _client.PostAsJsonAsync("api/v1/public/no-such-tenant/candidate-auth/verify", new VerifyCandidateLinkModel { Token = "x" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

public class PublicCandidateAuthRateLimitIT : IClassFixture<CandidateAuthRealServicesFactory>
{
    private readonly HttpClient _client;

    public PublicCandidateAuthRateLimitIT(CandidateAuthRealServicesFactory factory)
    {
        _client = factory.CreateClient();
        CandidateAuthIT.EnsureTenant(factory);
    }

    [Fact]
    public async Task CandidateAuthPolicy_AllowsTenRequestsPerMinutePerClient_ThenAnswers429()
    {
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 11; i++)
        {
            var response = await _client.PostAsJsonAsync(CandidateAuthIT.BaseUrl + "request-link", new RequestCandidateLinkModel { Email = $"user{i}@example.com" });
            statuses.Add(response.StatusCode);
        }

        Assert.All(statuses.Take(10), s => Assert.Equal(HttpStatusCode.Accepted, s));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[10]);
    }
}

/// <summary>Real services with DemoSite:CandidateLinksEnabled forced to the given value (a local
/// appsettings.development.json may enable it, so the "off" case sets it explicitly too).</summary>
public class DemoLinksFactory(string enabled) : CandidateAuthRealServicesFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["DemoSite:CandidateLinksEnabled"] = enabled }));
    }
}

public class DemoLinksDisabledFactory() : DemoLinksFactory("false");

public class DemoLinksEnabledFactory() : DemoLinksFactory("true");

public class PublicCandidateAuthDemoLinksDisabledIT : IClassFixture<DemoLinksDisabledFactory>
{
    private readonly HttpClient _client;

    public PublicCandidateAuthDemoLinksDisabledIT(DemoLinksDisabledFactory factory)
    {
        _client = factory.CreateClient();
        CandidateAuthIT.EnsureTenant(factory);
    }

    [Fact]
    public async Task DemoLinks_WhenDisabled_Returns404()
    {
        var response = await _client.GetAsync(CandidateAuthIT.BaseUrl + "demo-links");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

public class PublicCandidateAuthDemoLinksEnabledIT : IClassFixture<DemoLinksEnabledFactory>
{
    private readonly DemoLinksEnabledFactory _factory;
    private readonly HttpClient _client;

    public PublicCandidateAuthDemoLinksEnabledIT(DemoLinksEnabledFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        CandidateAuthIT.EnsureTenant(factory);

        using var context = TenantDataContextType.Create(factory.TenantOptions, factory.TenantId);
        if (!context.Candidate.Any(x => x.Email == "demo@example.com"))
        {
            var pipeline = new TenantEntity.Pipeline { Name = "Demo pipeline" };
            context.Pipeline.Add(pipeline);
            var job = new TenantEntity.Job { Title = "Senior Backend Engineer", PipelineId = pipeline.Id };
            context.Job.Add(job);
            var stage = new TenantEntity.PipelineStage
            {
                PipelineId = pipeline.Id,
                Name = "Onsite loop",
                Kind = StageKindConstants.Active,
                Milestone = StageMilestoneConstants.Applied,
            };
            context.PipelineStage.Add(stage);
            var candidate = new TenantEntity.Candidate { FirstName = "Dana", LastName = "Demo", Email = "demo@example.com" };
            context.Candidate.Add(candidate);
            context.Ticket.Add(new TenantEntity.Ticket
            {
                Title = "Dana Demo - Senior Backend Engineer",
                CandidateId = candidate.Id,
                JobId = job.Id,
                CurrentStageId = stage.Id,
                PortalToken = Guid.NewGuid().ToString("N"),
            });
            context.SaveChanges();
        }
    }

    [Fact]
    public async Task DemoLinks_WhenEnabled_Returns200WithATokenVerifyAccepts()
    {
        var response = await _client.GetAsync(CandidateAuthIT.BaseUrl + "demo-links");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var links = await response.Content.ReadFromJsonAsync<List<DemoCandidateLinkModel>>();
        var link = Assert.Single(links!);
        Assert.Equal("demo@example.com", link.Email);
        Assert.Equal("Dana Demo", link.Name);
        Assert.Equal(CandidateAuthIT.Slug, link.TenantSlug);
        Assert.Equal("Applied to Senior Backend Engineer \u2014 Onsite loop", link.Summary);
        Assert.True(link.ExpiresAtUtc > DateTime.UtcNow.AddMinutes(50));

        var verify = await _client.PostAsJsonAsync(CandidateAuthIT.BaseUrl + "verify", new VerifyCandidateLinkModel { Token = link.Token });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        var again = await _client.PostAsJsonAsync(CandidateAuthIT.BaseUrl + "verify", new VerifyCandidateLinkModel { Token = link.Token });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Fact]
    public async Task DemoLinks_UnknownTenantSlug_Returns404()
    {
        var response = await _client.GetAsync("api/v1/public/no-such-tenant/candidate-auth/demo-links");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DemoLinks_HasItsOwnLooserPolicy_ThirtyPerMinuteNot429AtEleven()
    {
        for (var i = 0; i < 12; i++)
        {
            var response = await _client.GetAsync(CandidateAuthIT.BaseUrl + "demo-links");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }
}
