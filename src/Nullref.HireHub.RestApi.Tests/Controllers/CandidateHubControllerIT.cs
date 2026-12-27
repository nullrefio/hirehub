using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// Like <see cref="CandidateAuthRealServicesFactory"/> (real mediator and services over the in-memory
/// databases) but ALSO puts the real staff JWT scheme back as the default authentication scheme.
/// CustomWebApplicationFactory swaps the default for the fake "TestScheme" so every other IT can act
/// as a staff user by header; here that would make "a candidate token sent to a staff endpoint"
/// meaningless, because the staff endpoint would never look at the token. With the real default in
/// place the staff pipeline is exactly the production one: JwtBearer (staff audience) ->
/// UserFederationMiddleware (email -> UserMapping) -> [HasPermission].
/// </summary>
public class CandidateHubRealAuthFactory : CandidateAuthRealServicesFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.Configure<AuthenticationOptions>(options =>
            {
                options.DefaultScheme = "Bearer";
                options.DefaultAuthenticateScheme = "Bearer";
                options.DefaultChallengeScheme = "Bearer";
            }));
    }
}

/// <summary>
/// CANDIDATE-HUB-PLAN.md §4 — the security-critical end-to-end checks for the candidate hub API, all
/// against real services and real JWT validation (in-memory databases): no/staff/expired/forged
/// tokens are 401, a valid candidate token sees only that person's data, and a candidate token is
/// rejected by real staff endpoints (the item the probe-controller tests in CandidateAuthTests
/// could not cover). Each request that reaches the controller counts against the per-IP
/// "public-application" limiter (30/min, one client address per host); this class stays well under.
/// </summary>
public class CandidateHubControllerIT : IClassFixture<CandidateHubRealAuthFactory>
{
    private const string MeUrl = "api/v1/candidate/me";
    private const string ApplicationsUrl = "api/v1/candidate/applications";
    private const string Jane = "jane@example.com";

    private readonly CandidateHubRealAuthFactory _factory;
    private readonly HttpClient _client;
    private readonly JwtSettings _settings;

    public CandidateHubControllerIT(CandidateHubRealAuthFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _settings = factory.Services.GetRequiredService<JwtSettings>();
        Seed();
    }

    // The factory (and its in-memory tenant) is shared by the class, so seed once.
    private static readonly object SeedLock = new();

    private void Seed()
    {
        lock (SeedLock)
        {
            using var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
            if (context.Candidate.Any(x => x.Email == Jane))
                return;

            context.Company.Add(new TenantEntity.Company { Name = "Acme Hub Co", LogoUrl = "https://cdn.example.com/l.png", PrimaryColorHex = "#abcdef" });
            var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
            var stageId = context.PipelineStage.Where(x => x.Kind == StageKindConstants.Active).OrderBy(x => x.Ordinal).First().Id;

            TenantEntity.Ticket Apply(string first, string email, string jobTitle)
            {
                var candidate = new TenantEntity.Candidate { FirstName = first, LastName = "Test", Email = email };
                var job = new TenantEntity.Job { Title = jobTitle, PipelineId = pipelineId };
                context.Candidate.Add(candidate);
                context.Job.Add(job);
                var ticket = new TenantEntity.Ticket
                {
                    Title = "t",
                    CandidateId = candidate.Id,
                    JobId = job.Id,
                    CurrentStageId = stageId,
                    PortalToken = Guid.NewGuid().ToString("N"),
                };
                context.Ticket.Add(ticket);
                return ticket;
            }

            var janesTicket = Apply("Jane", Jane, "Jane's Engineer Job");
            Apply("John", "john@example.com", "John's Secret Job");
            context.SaveChanges();

            context.Offer.Add(new TenantEntity.Offer
            {
                TicketId = janesTicket.Id,
                Status = OfferStatusConstants.Extended,
                Token = "janes-offer-token",
                CompensationAmount = 1,
                StartDate = DateTime.UtcNow.AddDays(10),
            });
            context.SaveChanges();
        }
    }

    private string CandidateToken(string email = Jane)
        => new CandidateTokenService(_settings).CreateToken(_factory.TenantId, "acme-hub", email).AccessToken;

    private string ExpiredCandidateToken()
        => CandidateAuthTestHelpers.Mint(_settings.CandidateSigningKey, _settings.Issuer, _settings.CandidateAudience, DateTime.UtcNow.AddMinutes(-30));

    /// <summary>A REAL staff token for a REAL provisioned user (UserAccount + UserMapping), signed the
    /// way TokenService does, so the staff pipeline accepts it.</summary>
    private string RealStaffToken(params PermissionConstants[] permissions)
    {
        var userId = _factory.Services.GetRequiredService<TestUserProvisioner>().GetOrCreateUserId(permissions);
        var staffSettings = new JwtSettings
        {
            Issuer = _settings.Issuer,
            Audience = _settings.Audience,
            SigningKey = string.IsNullOrEmpty(_settings.SigningKey) ? Nullref.HireHub.Hosting.Authentication.JwtValidationParametersFactory.DevelopmentStaffSigningKey : _settings.SigningKey,
        };
        return new TokenService(staffSettings).CreateToken(userId, $"{userId}@test.local").AccessToken;
    }

    private Task<HttpResponseMessage> Get(string url, string? bearer)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (bearer != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        return _client.SendAsync(request);
    }

    // ---------- the candidate routes ----------

    [Theory]
    [InlineData(MeUrl)]
    [InlineData(ApplicationsUrl)]
    public async Task NoToken_Returns401(string url)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Get(url, null)).StatusCode);

    [Theory]
    [InlineData(MeUrl)]
    [InlineData(ApplicationsUrl)]
    public async Task StaffToken_Returns401_EvenForARealStaffUserWithEveryPermission(string url)
    {
        var staff = RealStaffToken(Enum.GetValues<PermissionConstants>());

        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(url, staff)).StatusCode);
    }

    [Theory]
    [InlineData(MeUrl)]
    [InlineData(ApplicationsUrl)]
    public async Task ExpiredCandidateToken_Returns401(string url)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Get(url, ExpiredCandidateToken())).StatusCode);

    [Fact]
    public async Task CandidateTokenSignedWithTheStaffKey_Returns401()
    {
        var forged = CandidateAuthTestHelpers.Mint(
            string.IsNullOrEmpty(_settings.SigningKey) ? Nullref.HireHub.Hosting.Authentication.JwtValidationParametersFactory.DevelopmentStaffSigningKey : _settings.SigningKey,
            _settings.Issuer, _settings.CandidateAudience, DateTime.UtcNow.AddMinutes(30));

        Assert.Equal(HttpStatusCode.Unauthorized, (await Get(ApplicationsUrl, forged)).StatusCode);
    }

    [Fact]
    public async Task ValidCandidateToken_Applications_ReturnsOnlyThatPersonsData()
    {
        var response = await Get(ApplicationsUrl, CandidateToken());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(text);
        var item = Assert.Single(document.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("Jane's Engineer Job", item.GetProperty("jobTitle").GetString());
        Assert.Equal("Active", item.GetProperty("stageKind").GetString());
        var action = Assert.Single(item.GetProperty("pendingActions").EnumerateArray());
        Assert.Equal("RespondToOffer", action.GetProperty("kind").GetString());
        Assert.Equal("janes-offer-token", action.GetProperty("token").GetString());
        Assert.DoesNotContain("John", text);

        // Nothing internal leaks: the exact set of properties a hub application exposes.
        Assert.Equal(
            ["appliedAt", "contactEmail", "contactName", "enteredStageAt", "jobTitle", "outcomeReasonName", "pendingActions", "stageKind", "stageLabel", "ticketId"],
            item.EnumerateObject().Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task ValidCandidateToken_Me_ReturnsTheProfileAndBranding()
    {
        var response = await Get(MeUrl, CandidateToken("JANE@example.com"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var me = document.RootElement;
        Assert.Equal("Jane", me.GetProperty("firstName").GetString());
        Assert.Equal("Acme Hub Co", me.GetProperty("companyName").GetString());
        Assert.Equal("#abcdef", me.GetProperty("companyPrimaryColorHex").GetString());
        Assert.Equal("acme-hub", me.GetProperty("tenantSlug").GetString());
    }

    [Fact]
    public async Task ValidCandidateTokenForAnEmailWithNoRows_ApplicationsIsEmpty200_MeIs404()
    {
        var token = CandidateToken("nobody@example.com");

        var applications = await Get(ApplicationsUrl, token);
        var me = await Get(MeUrl, token);

        Assert.Equal(HttpStatusCode.OK, applications.StatusCode);
        using var document = JsonDocument.Parse(await applications.Content.ReadAsStringAsync());
        Assert.Empty(document.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, me.StatusCode);
    }

    // ---------- a candidate token on the staff pipeline ----------

    [Theory]
    [InlineData("api/v1/users/me")]
    [InlineData("api/v1/tickets")]
    [InlineData("api/v1/candidates")]
    public async Task CandidateToken_OnARealStaffEndpoint_Returns401(string url)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Get(url, CandidateToken())).StatusCode);

    [Fact]
    public async Task StaffEndpoints_RealStaffToken_IsAccepted_SoTheCandidate401sAboveAreAboutTheTokenNotTheEndpoint()
    {
        var me = await Get("api/v1/users/me", RealStaffToken());

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task StaffCandidateRecordsRoute_IsNotCapturedByTheCandidateHubMiddleware()
    {
        // "api/v1/candidates" is the staff API; the singular "api/v1/candidate" prefix must not swallow it.
        // A real staff user with no permission gets past the middleware to [HasPermission] and is 403.
        var response = await Get("api/v1/candidates", RealStaffToken());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // ---------- the portal is untouched ----------

    [Fact]
    public async Task Portal_ResponseShapeIsUnchanged_AndHubDoesNotAddAnythingToIt()
    {
        var slug = CandidateAuthIT.Slug;
        CandidateAuthIT.EnsureTenant(_factory, slug);
        string portalToken;
        using (var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId))
            portalToken = context.Ticket.First(x => x.Candidate!.Email == Jane).PortalToken;

        var response = await _client.GetAsync($"api/v1/public/{slug}/portal/{portalToken}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(
            ["companyLogoUrl", "companyName", "companyPrimaryColorHex", "contactEmail", "contactName", "jobTitle", "outcomeReasonName", "stageKind", "stageLabel"],
            document.RootElement.EnumerateObject().Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray());
        Assert.Equal("Jane's Engineer Job", document.RootElement.GetProperty("jobTitle").GetString());
        Assert.Equal("Acme Hub Co", document.RootElement.GetProperty("companyName").GetString());
    }
}
