using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Models;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.MobileAuth.Services;

/// <summary>DEMO ONLY: the mobile app's account picker and its sign-in without email or code, gated by <c>DemoSite:CandidateLinksEnabled</c> (default off).</summary>
public class CandidateMobileDemoAccountsTests : CandidateMobileAuthTestBase
{
    private Guid _pipelineId;
    private Guid _jobId;
    private readonly Dictionary<string, Guid> _stages = [];

    private IConfiguration Enabled(string? value = "true")
        => CandidateConfig(new Dictionary<string, string?> { [CandidateAuthService.DemoLinksEnabledConfigKey] = value });

    private Guid Stage(string name)
    {
        if (_stages.TryGetValue(name, out var id))
            return id;

        using var context = OpenTenantContext();
        if (_pipelineId == Guid.Empty)
        {
            var pipeline = new TenantEntity.Pipeline { Name = "Default" };
            context.Pipeline.Add(pipeline);
            var job = new TenantEntity.Job { Title = "Night-shift RN", PipelineId = pipeline.Id };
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

    /// <summary>Adds a candidate with one ticket per stage name given and returns the candidate id.</summary>
    private Guid AddDemoCandidate(string first, string? email, params string[] stageNames)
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
        return candidate.Id;
    }

    private static CandidateMobileDemoLoginModel DemoBody(string key, string slug = Slug, string deviceId = "phone-1")
        => new() { TenantSlug = slug, Key = key, Device = Device(deviceId) };

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    [InlineData("nonsense")]
    public async Task Disabled_BothCallsThrow_AndNoSessionIsWritten(string? enabled)
    {
        var id = AddDemoCandidate("Ann", "ann@example.com", "Applied");
        var service = BuildCandidateAuth(Enabled(enabled));

        await Assert.ThrowsAsync<DemoAccountsUnavailableException>(() => service.GetDemoAccounts(Slug));
        await Assert.ThrowsAsync<DemoAccountsUnavailableException>(() => service.DemoLogin(DemoBody(id.ToString("N"))));

        using var context = OpenTenantContext();
        Assert.Empty(context.MobileSession);
    }

    [Theory]
    [InlineData("no-such-agency")]
    [InlineData("")]
    public async Task UnknownAgency_Throws(string slug)
    {
        var id = AddDemoCandidate("Ann", "ann@example.com", "Applied");
        var service = BuildCandidateAuth(Enabled());

        await Assert.ThrowsAsync<DemoAccountsUnavailableException>(() => service.GetDemoAccounts(slug));
        await Assert.ThrowsAsync<DemoAccountsUnavailableException>(() => service.DemoLogin(DemoBody(id.ToString("N"), slug.Length == 0 ? "x" : slug)));
    }

    [Fact]
    public async Task GetDemoAccounts_ReturnsKeyNameAndHeadline_NeverTheEmail_OnlyForCandidatesWithApplications()
    {
        var ann = AddDemoCandidate("Ann", "ann@example.com", "Interview");
        AddDemoCandidate("NoMail", null, "Applied");
        AddDemoCandidate("NoTicket", "noticket@example.com");

        var result = await BuildCandidateAuth(Enabled()).GetDemoAccounts(Slug);

        var item = Assert.Single(result.Items);
        Assert.Equal(ann.ToString("N"), item.Key);
        Assert.Equal("Ann Demo", item.DisplayName);
        Assert.Equal("Applied to Night-shift RN — Interview", item.Headline);
        var json = System.Text.Json.JsonSerializer.Serialize(result);
        Assert.DoesNotContain("example.com", json);
        Assert.DoesNotContain("@", json);
    }

    [Fact]
    public async Task GetDemoAccounts_PicksAtMostSix_Deterministically_WithDistinctStagesFirst()
    {
        for (var i = 0; i < 8; i++)
            AddDemoCandidate($"C{i}", $"c{i}@example.com", i % 2 == 0 ? "Applied" : "Offer");
        AddDemoCandidate("Dee", "dee@example.com", "Screen");

        var first = await BuildCandidateAuth(Enabled()).GetDemoAccounts(Slug);
        var second = await BuildCandidateAuth(Enabled()).GetDemoAccounts(Slug);

        Assert.Equal(CandidateMobileAuthService.MaxDemoAccounts, first.Items.Count);
        Assert.Equal(first.Items.Select(x => x.Key), second.Items.Select(x => x.Key));
        Assert.Equal(first.Items.Count, first.Items.Select(x => x.Key).Distinct().Count());
        Assert.Contains(first.Items, x => x.Headline!.EndsWith("Screen"));
        Assert.Contains(first.Items, x => x.Headline!.EndsWith("Offer"));
    }

    [Fact]
    public async Task DemoLogin_SignsTheCandidateIn_WithTheSameResponseAndSessionAsVerifyCode_AndNeedsNoEmail()
    {
        var id = AddDemoCandidate("Ann", "Ann@Example.com", "Applied");

        var result = await BuildCandidateAuth(Enabled()).DemoLogin(DemoBody(id.ToString("N")));

        Assert.Equal(Slug, result.TenantSlug);
        Assert.Equal("Acme Staffing", result.TenantName);
        Assert.Equal("ann@example.com", result.Email);
        Assert.StartsWith($"{Slug}.", result.RefreshToken);
        Assert.True(result.RefreshTokenExpiresAtUtc > DateTime.UtcNow.AddDays(89));
        Assert.InRange(result.AccessTokenExpiresAtUtc, DateTime.UtcNow.AddMinutes(59), DateTime.UtcNow.AddMinutes(61));

        using var context = OpenTenantContext();
        var session = Assert.Single(context.MobileSession);
        Assert.Equal("phone-1", session.DeviceId);
        Assert.Empty(context.CandidateLoginToken);   // no email and no code row was involved
        Assert.Empty(EmailSender.Sent);
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("00000000000000000000000000000000")]
    public async Task DemoLogin_WithAKeyThatNamesNoCandidate_Throws(string key)
    {
        AddDemoCandidate("Ann", "ann@example.com", "Applied");

        await Assert.ThrowsAsync<DemoAccountsUnavailableException>(() => BuildCandidateAuth(Enabled()).DemoLogin(DemoBody(key)));
    }

    [Fact]
    public async Task DemoLogin_ForACandidateWithoutAnEmail_Throws()
    {
        var id = AddDemoCandidate("NoMail", null, "Applied");

        await Assert.ThrowsAsync<DemoAccountsUnavailableException>(() => BuildCandidateAuth(Enabled()).DemoLogin(DemoBody(id.ToString("N"))));
    }

    [Fact]
    public async Task DemoLogin_WithAKeyOfAnotherTenant_Throws()
    {
        var ann = AddDemoCandidate("Ann", "ann@example.com", "Applied");
        var otherTenantId = Guid.NewGuid();
        var otherOptions = new DbContextOptionsBuilder<TenantDataContextType>()
            .UseInMemoryDatabase($"tenant-other-{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        using (var seed = TenantDataContextType.Create(otherOptions, otherTenantId))
        {
            seed.Database.EnsureCreated();
            seed.SaveChanges();
        }
        using (var admin = OpenAdminContext())
        {
            admin.Tenant.Add(new AdminEntity.Tenant(otherTenantId) { Name = "Other Co", Slug = "other", IsCreated = true });
            admin.SaveChanges();
        }

        Func<Guid, DbContextOptions<TenantDataContextType>> factory = id => id == otherTenantId ? otherOptions : TenantOptions;
        var service = GetAdminService<CandidateMobileAuthService>(Dispatcher, new CandidateTokenService(Settings()), userContext, Enabled(), factory);

        // The key is Acme's candidate; asked of the other agency it names nobody.
        await Assert.ThrowsAsync<DemoAccountsUnavailableException>(() => service.DemoLogin(DemoBody(ann.ToString("N"), "other")));
        Assert.Equal("ann@example.com", (await service.DemoLogin(DemoBody(ann.ToString("N")))).Email);
    }
}
