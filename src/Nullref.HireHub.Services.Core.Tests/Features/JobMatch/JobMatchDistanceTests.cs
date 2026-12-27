using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;
using Nullref.HireHub.Services.Core.Tests.Features.Geography;

namespace Nullref.HireHub.Services.Core.Tests.Features.JobMatch;

/// <summary>Chunk 68c: the distance reason of the job match. "About N mi from home" only when the candidate's home point and the job's facility point are both known; ranks (+10 inside the local radius for someone who wants local work or
/// has not said, -5 outside it for someone who wants local work) and never drops a job. The rule is pure; the service tests show the candidate app, the digest and the unchanged behaviour without a point.</summary>
public class JobMatchDistanceTests : JobMatchTestBase
{
    private static readonly DateOnly Today = new(2027, 1, 15);
    private static readonly GeoPoint Home = new(45.5086, -122.6883);

    private static GeoPoint North(double miles) => new(Home.Latitude + miles / GeoMath.EarthRadiusMiles * 180d / Math.PI, Home.Longitude);

    private static TenantEntity.CandidateAvailability Availability(CandidateTravelPreferenceConstants? travel = null)
        => new() { TravelPreference = travel };

    private static TenantEntity.Job Job() => new() { Title = "RN" };

    // ---- the pure rule

    [Fact]
    public void WithBothPoints_TheReasonSaysTheWholeMiles()
    {
        var fit = JobMatchRules.Evaluate(Availability(), Job(), Today, Home, North(34), 50)!;

        Assert.Contains("About 34 mi from home", fit.Reasons);
    }

    [Fact]
    public void TheSameZip_HasItsOwnWording()
    {
        var fit = JobMatchRules.Evaluate(Availability(), Job(), Today, Home, Home, 50)!;

        Assert.Contains(JobMatchRules.SameZipReason, fit.Reasons);
        Assert.All(fit.Reasons, x => Assert.True(JobMatchRules.IsDistanceReason(x)));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void WithoutBothPoints_NothingIsSaidOrScored(bool homeKnown, bool jobKnown)
    {
        var plain = JobMatchRules.Evaluate(Availability(CandidateTravelPreferenceConstants.Local), Job(), Today)!;

        var fit = JobMatchRules.Evaluate(Availability(CandidateTravelPreferenceConstants.Local), Job(), Today, homeKnown ? Home : null, jobKnown ? North(10) : null, 50)!;

        Assert.Equal(plain.Reasons, fit.Reasons);
        Assert.Equal(plain.Score, fit.Score);
    }

    [Theory]
    [InlineData(CandidateTravelPreferenceConstants.Local, 30, 10)]
    [InlineData(null, 30, 10)]
    [InlineData(CandidateTravelPreferenceConstants.Travel, 30, 0)]
    [InlineData(CandidateTravelPreferenceConstants.Both, 30, 0)]
    [InlineData(CandidateTravelPreferenceConstants.Local, 50, 10)]
    [InlineData(CandidateTravelPreferenceConstants.Local, 80, -5)]
    [InlineData(null, 80, 0)]
    [InlineData(CandidateTravelPreferenceConstants.Travel, 80, 0)]
    public void TheRanking_IsPlusTenInsideAndMinusFiveOutside_ForSomeoneWhoWantsLocalWork(CandidateTravelPreferenceConstants? travel, double miles, int expected)
    {
        var fit = JobMatchRules.Evaluate(Availability(travel), Job(), Today, Home, North(miles), 50)!;

        Assert.Equal(expected, fit.Score);
    }

    [Fact]
    public void ARadiusThatIsOff_AddsTheReasonButNoRanking()
    {
        var fit = JobMatchRules.Evaluate(Availability(CandidateTravelPreferenceConstants.Local), Job(), Today, Home, North(30), null)!;

        Assert.Equal(0, fit.Score);
        Assert.Contains("About 30 mi from home", fit.Reasons);
    }

    [Fact]
    public void ADistantJob_IsNeverDropped()
        => Assert.NotNull(JobMatchRules.Evaluate(Availability(CandidateTravelPreferenceConstants.Local), Job(), Today, Home, North(2400), 50));

    [Fact]
    public void TheReasonWording_NeverMentionsTaxOrStipendRules()
    {
        var all = new[] { JobMatchRules.SameZipReason, JobMatchRules.Evaluate(Availability(), Job(), Today, Home, North(34), 50)!.Reasons.Single() };
        Assert.All(all, text => Assert.Null(GeoWording.Forbidden(text)));
    }

    // ---- the services

    private Guid SeedJobAt(string title, GeoPoint? point, string? zip = null)
    {
        var job = SeedJob(title);
        var (_, facility) = SeedClientWithFacility("Mercy Health", $"{title} hospital");
        using var context = OpenTenantContext();
        var row = context.Facility.Single(x => x.Id == facility);
        row.Latitude = point?.Latitude;
        row.Longitude = point?.Longitude;
        row.PostalCode = zip;
        context.Job.Single(x => x.Id == job).FacilityId = facility;
        context.SaveChanges();
        return job;
    }

    private void SetHome(Guid profile, GeoPoint? point)
    {
        using var context = OpenTenantContext();
        var row = context.Candidate.Single(x => x.Id == profile);
        row.HomeLatitude = point?.Latitude;
        row.HomeLongitude = point?.Longitude;
        context.SaveChanges();
    }

    private void SetRadius(int? miles)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault() ?? context.Company.Add(new TenantEntity.Company { Name = "Acme" }).Entity;
        company.LocalRadiusMiles = miles;
        context.SaveChanges();
    }

    [Fact]
    public async Task TheCandidateAppList_ShowsTheDistanceReason_AndRanksTheNearJobFirst()
    {
        await BuildAvailability().Save(new Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models.SaveCandidateAvailabilityModel
        {
            Windows = [], PreferredStates = [], Specialties = [], TravelPreference = CandidateTravelPreferenceConstants.Local,
        });
        var profile = SeedProfile();
        SetHome(profile, Home);
        SetRadius(50);
        var far = SeedJobAt("Far job", North(300));
        var near = SeedJobAt("Near job", North(20));
        var lookedUp = SeedJobAt("Zip only job", null, "97201");

        var items = (await BuildMatches().List(1)).Items;

        // The two local jobs earn +10 each, the far one loses 5: it is last, not dropped.
        Assert.Equal(far, items[^1].JobId);
        Assert.Equivalent(new[] { near, lookedUp }, items.Take(2).Select(x => x.JobId));
        Assert.Contains("About 20 mi from home", items.Single(x => x.JobId == near).MatchReasons);
        Assert.Contains("About 300 mi from home", items.Single(x => x.JobId == far).MatchReasons);
        Assert.Contains(JobMatchRules.SameZipReason, items.Single(x => x.JobId == lookedUp).MatchReasons);
    }

    [Fact]
    public async Task WithoutAHomePoint_TheListHasNoDistanceReason_AndTheOrderIsUnchanged()
    {
        await BuildAvailability().Save(Open());
        SeedProfile();
        SetRadius(50);
        SeedJobAt("Near job", North(20));

        var items = (await BuildMatches().List(1)).Items;

        Assert.Single(items);
        Assert.DoesNotContain(items[0].MatchReasons, JobMatchRules.IsDistanceReason);
    }

    [Fact]
    public async Task AJobWithNoFacilityPoint_GetsNoDistanceReason()
    {
        await BuildAvailability().Save(Open());
        var profile = SeedProfile();
        SetHome(profile, Home);
        SeedJob("No facility job");
        SeedJobAt("Unknown zip job", null, "99999");

        var items = (await BuildMatches().List(1)).Items;

        Assert.Equal(2, items.Count);
        Assert.All(items, x => Assert.DoesNotContain(x.MatchReasons, JobMatchRules.IsDistanceReason));
    }

    [Fact]
    public async Task TheNewestCandidateRow_SuppliesTheHomePoint()
    {
        await BuildAvailability().Save(Open());
        var older = SeedProfile();
        SetHome(older, North(500));
        await Task.Delay(20);
        var newer = SeedProfile();
        SetHome(newer, Home);
        SeedJobAt("Near job", North(10));

        var items = (await BuildMatches().List(1)).Items;

        Assert.Contains("About 10 mi from home", Assert.Single(items).MatchReasons);
    }
}
