using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateAuth.Services;

/// <summary>DEMO SITE ONLY: CandidateAuthService.GetDemoLinks mints real single-use tokens for
/// server-chosen sample candidates, gated by DemoSite:CandidateLinksEnabled (default off).</summary>
public class CandidateAuthDemoLinksTests : TestBase
{
    private const string Slug = "acme";

    public CandidateAuthDemoLinksTests()
    {
        using var admin = OpenAdminContext();
        admin.Tenant.Add(new AdminEntity.Tenant(TenantId) { Name = "Acme Test Co", Slug = Slug, IsCreated = true });
        admin.SaveChanges();
    }

    private static JwtSettings Settings() => new()
    {
        Issuer = "hirehub",
        Audience = "hirehub-clients",
        SigningKey = "staff-signing-key-for-tests-0123456789-abcdef",
        CandidateAudience = "hirehub-candidate",
        CandidateSigningKey = "candidate-signing-key-for-tests-0123456789-abcdef",
        CandidateExpirationMinutes = 60,
    };

    private static IConfiguration Config(string? enabled)
        => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [CandidateAuthService.DemoLinksEnabledConfigKey] = enabled }).Build();

    private CandidateAuthService Build(string? enabled = "true")
        => GetService<CandidateAuthService>(OpenAdminContext(), new CandidateLinkDispatcher(), new CandidateTokenService(Settings()), Config(enabled));

    private Guid _pipelineId;
    private Guid _jobId;
    private readonly Dictionary<string, Guid> _stages = [];

    private Guid Stage(string name)
    {
        if (_stages.TryGetValue(name, out var id))
            return id;

        using var context = OpenTenantContext();
        if (_pipelineId == Guid.Empty)
        {
            var pipeline = new TenantEntity.Pipeline { Name = "Default" };
            context.Pipeline.Add(pipeline);
            var job = new TenantEntity.Job { Title = "Senior Backend Engineer", PipelineId = pipeline.Id };
            context.Job.Add(job);
            context.SaveChanges();
            _pipelineId = pipeline.Id;
            _jobId = job.Id;
        }

        var stage = new TenantEntity.PipelineStage
        {
            PipelineId = _pipelineId,
            Name = name,
            Ordinal = _stages.Count,
            Kind = StageKindConstants.Active,
            Milestone = StageMilestoneConstants.Applied,
        };
        context.PipelineStage.Add(stage);
        context.SaveChanges();
        _stages[name] = stage.Id;
        return stage.Id;
    }

    /// <summary>Adds a candidate with one ticket per stage name given (none = no application).</summary>
    private void AddCandidate(string first, string? email, params string[] stageNames)
    {
        var stageIds = stageNames.Select(Stage).ToList();
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate { FirstName = first, LastName = "Demo", Email = email };
        context.Candidate.Add(candidate);
        var age = 0;
        foreach (var stageId in stageIds)
        {
            context.Ticket.Add(new TenantEntity.Ticket
            {
                Title = $"{first} ticket",
                CandidateId = candidate.Id,
                JobId = _jobId,
                CurrentStageId = stageId,
                CurrentStageEnteredAt = DateTime.UtcNow.AddDays(-age++),
                PortalToken = Guid.NewGuid().ToString("N"),
            });
        }

        context.SaveChanges();
    }

    private Task<CandidateSessionModel> Verify(string token)
        => Build().Verify(new VerifyCandidateLinkModel { Token = token });

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("false")]
    [InlineData("nonsense")]
    public async Task GetDemoLinks_WhenNotEnabled_Throws_AndWritesNothing(string? enabled)
    {
        AddCandidate("Ann", "ann@example.com", "Applied");

        await Assert.ThrowsAsync<DemoCandidateLinksDisabledException>(() => Build(enabled).GetDemoLinks());

        using var context = OpenTenantContext();
        Assert.Empty(context.CandidateLoginToken);
    }

    [Fact]
    public async Task GetDemoLinks_Enabled_ReturnsRealTokens_VerifyAcceptsExactlyOnce_AndOnlyHashesAreStored()
    {
        AddCandidate("Ann", "Ann@Example.com", "Onsite loop");

        var link = Assert.Single(await Build().GetDemoLinks());

        Assert.Equal("Ann Demo", link.Name);
        Assert.Equal("ann@example.com", link.Email);
        Assert.Equal(Slug, link.TenantSlug);
        Assert.Equal("Applied to Senior Backend Engineer — Onsite loop", link.Summary);
        Assert.InRange(link.ExpiresAtUtc, DateTime.UtcNow.AddMinutes(59), DateTime.UtcNow.AddMinutes(61));
        Assert.Equal(TimeSpan.FromMinutes(60), CandidateAuthService.DemoLinkLifetime);

        using (var context = OpenTenantContext())
        {
            var row = Assert.Single(context.CandidateLoginToken);
            Assert.Equal(CandidateLoginTokenHasher.Hash(link.Token), row.TokenHash);
            Assert.NotEqual(link.Token, row.TokenHash);
            Assert.Equal("ann@example.com", row.EmailNormalized);
        }

        var session = await Verify(link.Token);
        Assert.Equal(Slug, session.TenantSlug);
        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => Verify(link.Token));
    }

    [Fact]
    public async Task GetDemoLinks_SkipsCandidatesWithoutEmailOrWithoutApplications()
    {
        AddCandidate("NoMail", null, "Applied");
        AddCandidate("Blank", "", "Applied");
        AddCandidate("NoTicket", "noticket@example.com");
        AddCandidate("Ok", "ok@example.com", "Applied");

        var links = await Build().GetDemoLinks();

        Assert.Equal("ok@example.com", Assert.Single(links).Email);
    }

    [Fact]
    public async Task GetDemoLinks_PicksAtMostThree_PrefersMultiApplicationAndDistinctStages_Deterministically()
    {
        AddCandidate("A", "a@example.com", "Applied");
        AddCandidate("B", "b@example.com", "Applied");
        AddCandidate("C", "c@example.com", "Offer");
        AddCandidate("D", "d@example.com", "Applied");
        AddCandidate("Z", "z@example.com", "Onsite", "Applied", "Screen");

        var first = await Build().GetDemoLinks();
        var second = await Build().GetDemoLinks();

        Assert.Equal(3, first.Count);
        Assert.Equal(["z@example.com", "a@example.com", "c@example.com"], first.Select(x => x.Email).ToArray());
        Assert.Equal(first.Select(x => x.Email), second.Select(x => x.Email));
        Assert.StartsWith("3 applications, latest: Senior Backend Engineer — ", first[0].Summary);
        Assert.NotEqual(first[0].Token, second[0].Token);
    }

    [Fact]
    public async Task GetDemoLinks_DeletesThatEmailsExpiredRows_AndHasNoThrottle()
    {
        AddCandidate("Ann", "ann@example.com", "Applied");
        var old = DateTime.UtcNow.AddMinutes(-90);
        using (var context = OpenTenantContext())
        {
            context.CandidateLoginToken.Add(new TenantEntity.CandidateLoginToken { EmailNormalized = "ann@example.com", TokenHash = "old-ann", CreatedAt = old, ExpiresAt = old.AddMinutes(15) });
            context.CandidateLoginToken.Add(new TenantEntity.CandidateLoginToken { EmailNormalized = "other@example.com", TokenHash = "old-other", CreatedAt = old, ExpiresAt = old.AddMinutes(15) });
            context.SaveChanges();
        }

        for (var i = 0; i < 5; i++)
            Assert.Single(await Build().GetDemoLinks());

        using var check = OpenTenantContext();
        Assert.DoesNotContain(check.CandidateLoginToken, x => x.TokenHash == "old-ann");
        Assert.Contains(check.CandidateLoginToken, x => x.TokenHash == "old-other");
        Assert.Equal(5, check.CandidateLoginToken.Count(x => x.EmailNormalized == "ann@example.com"));
    }

    [Fact]
    public async Task GetDemoLinks_OnlyReturnsTheAmbientTenantsCandidates_AndItsTokensDoNotWorkElsewhere()
    {
        AddCandidate("Ann", "ann@example.com", "Applied");

        // A second tenant with its own in-memory schema and its own candidate.
        var otherTenantId = Guid.NewGuid();
        var otherOptions = new DbContextOptionsBuilder<TenantDataContextType>()
            .UseInMemoryDatabase($"tenant-other-{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        using (var seed = TenantDataContextType.Create(otherOptions, otherTenantId))
        {
            seed.Database.EnsureCreated();
            var pipeline = new TenantEntity.Pipeline { Name = "P" };
            seed.Pipeline.Add(pipeline);
            var job = new TenantEntity.Job { Title = "Other Job", PipelineId = pipeline.Id };
            seed.Job.Add(job);
            var stage = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Applied", Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
            seed.PipelineStage.Add(stage);
            var candidate = new TenantEntity.Candidate { FirstName = "Olga", LastName = "Other", Email = "olga@other.example" };
            seed.Candidate.Add(candidate);
            seed.Ticket.Add(new TenantEntity.Ticket { Title = "t", CandidateId = candidate.Id, JobId = job.Id, CurrentStageId = stage.Id, PortalToken = Guid.NewGuid().ToString("N") });
            seed.SaveChanges();
        }
        using (var admin = OpenAdminContext())
        {
            admin.Tenant.Add(new AdminEntity.Tenant(otherTenantId) { Name = "Other Co", Slug = "other", IsCreated = true });
            admin.SaveChanges();
        }
        var otherConfiguration = new ServiceConfiguration(TenantDataContextType.Create(otherOptions, otherTenantId), NullLoggerFactory.Instance, new UserContextModel { TenantId = otherTenantId });
        var otherAuth = new CandidateAuthService(otherConfiguration, OpenAdminContext(), new CandidateLinkDispatcher(), new CandidateTokenService(Settings()), Config("true"));

        var mine = Assert.Single(await Build().GetDemoLinks());
        var theirs = Assert.Single(await otherAuth.GetDemoLinks());

        Assert.Equal("ann@example.com", mine.Email);
        Assert.Equal("olga@other.example", theirs.Email);
        Assert.Equal("other", theirs.TenantSlug);
        await Assert.ThrowsAsync<CandidateLinkInvalidException>(() => otherAuth.Verify(new VerifyCandidateLinkModel { Token = mine.Token }));
        Assert.NotNull(await Verify(mine.Token));
    }
}
