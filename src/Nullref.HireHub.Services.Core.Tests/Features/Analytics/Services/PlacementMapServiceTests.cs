using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 68d: <c>GetPlacementMap</c> end to end on the in-memory database. The service reads today from the clock, so dates are written relative to <see cref="Today"/>. The arithmetic is in <see cref="PlacementMapRulesTests"/>; this covers the query and who may see what.</summary>
public class PlacementMapServiceTests : PlacementMapTestBase
{
    private static DateOnly Today => AssignmentRules.TodayUtc();

    private AnalyticsService Analytics() => GetService<AnalyticsService>(GetJobAuthorizationService());

    [Fact]
    public async Task AnEmptyTenant_GivesAnEmptyMap()
    {
        SignInAsAdmin();

        var report = await Analytics().GetPlacementMap(false);

        Assert.Equal(Today, report.Today);
        Assert.Equal((0, 0, 0), (report.TotalHeads, report.TotalOpenOpenings, report.UnmappedFacilityCount));
        Assert.Empty(report.Facilities);
        Assert.Null(report.Flows);
    }

    [Fact]
    public async Task OnlyAssignmentsActiveToday_AreOnTheMap_AndOpenOrdersOfOpenJobsAreCounted()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var riverside = SeedFacility("Riverside", "OR", 45.5, -122.6);
        var summit = SeedFacility("Summit", "WA", 47.6, -122.3);
        PlaceAt(world, Today, riverside, 10);
        PlaceAt(world, Today, riverside, 40);
        PlaceAt(world, Today, riverside, 0);                                      // last day: still active
        PlaceAt(world, Today, riverside, -1);                                     // ended yesterday
        PlaceAt(world, Today, riverside, 30, stored: AssignmentStatusConstants.Cancelled);
        PlaceAt(world, Today, riverside, 30, stored: AssignmentStatusConstants.EndedEarly);
        var future = PlaceAt(world, Today, summit, 60);
        using (var context = OpenTenantContext())
        {
            var row = context.Assignment.Single(x => x.Id == future);
            row.StartDate = Today.AddDays(3);
            context.SaveChanges();
        }

        var job = SeedJobAt(world, summit);
        OpenOrder(job);
        OpenOrder(job);
        OpenOrder(job, closed: true);
        var closedJob = SeedJobAt(world, summit);
        OpenOrder(closedJob);
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == closedJob).IsOpen = false;
            context.SaveChanges();
        }

        var report = await Analytics().GetPlacementMap(false);

        var r = report.Facilities.Single(x => x.FacilityId == riverside);
        Assert.Equal((3, Today, PlacementEndingBandConstants.Within14Days), (r.HeadsNow, r.SoonestEndDate, r.EndingBand));
        var s = report.Facilities.Single(x => x.FacilityId == summit);
        Assert.Equal((0, 2, PlacementEndingBandConstants.NoneOnAssignment), (s.HeadsNow, s.OpenOpenings, s.EndingBand));
        Assert.Equal((3, 2, 0), (report.TotalHeads, report.TotalOpenOpenings, report.UnmappedFacilityCount));
        Assert.Equal(("Riverside", "OR"), (r.Name, r.State));
    }

    [Fact]
    public async Task AFacilityWithoutAPoint_AndAnAssignmentWithoutAFacility_AreUnmapped()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var mobile = SeedFacility("Mobile Clinic Unit", "OR");
        PlaceAt(world, Today, mobile, 20);
        PlaceAt(world, Today, null, 20);

        var report = await Analytics().GetPlacementMap(false);

        Assert.Equal(2, report.UnmappedFacilityCount);
        Assert.Equal("No facility recorded", report.Facilities[^1].Name);
        Assert.All(report.Facilities, x => Assert.Null(x.Latitude));
    }

    [Fact]
    public async Task AFacilityWithOnlyAZip_GetsItsPointFromTheZipLookup()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        PlaceAt(world, Today, SeedFacility("Portland site", "OR", postalCode: "97201"), 20);

        var report = await Analytics().GetPlacementMap(false);

        Assert.NotNull(Assert.Single(report.Facilities).Latitude);
        Assert.Equal(0, report.UnmappedFacilityCount);
    }

    [Fact]
    public async Task AConfidentialJob_IsLeftOut_ForACallerWithoutAGrant_AndKeptWithTenantWideOrJobAccess()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var facility = SeedFacility("Riverside", "OR", 45.5, -122.6);
        var secret = SeedJobAt(world, facility, confidential: true);
        PlaceAt(world, Today, facility, 20, jobId: secret);
        OpenOrder(secret);
        PlaceAt(world, Today, facility, 20);
        var openJob = SeedJobAt(world, facility);
        OpenOrder(openJob);

        var admin = await Analytics().GetPlacementMap(false);
        Assert.Equal((2, 2), (admin.TotalHeads, admin.TotalOpenOpenings));

        var viewer = SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        var without = await Analytics().GetPlacementMap(false);
        Assert.Equal((1, 1), (without.TotalHeads, without.TotalOpenOpenings));

        GrantJobRole(secret, viewer);
        var granted = await Analytics().GetPlacementMap(false);
        Assert.Equal((2, 2), (granted.TotalHeads, granted.TotalOpenOpenings));

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics, PermissionConstants.ViewConfidentialJobs);
        Assert.Equal(2, (await Analytics().GetPlacementMap(false)).TotalHeads);
    }

    [Fact]
    public async Task WithViewRates_GrossProfitIsPerFacility_WithheldUnderFive_AndTheTotalIsShown()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var big = SeedFacility("Big", "OR", 45.5, -122.6);
        var small = SeedFacility("Small", "WA", 47.6, -122.3);
        for (var i = 0; i < 5; i++)
            PlaceAt(world, Today, big, 100);
        PlaceAt(world, Today, small, 100);

        var report = await Analytics().GetPlacementMap(false);

        Assert.True(report.CanViewRates);
        var bigRow = report.Facilities.Single(x => x.FacilityId == big);
        Assert.Equal(3600m, bigRow.GrossProfitPerWeek);   // five people at (70 - 50) x 36 = 720 for a full week
        Assert.False(bigRow.GrossProfitSuppressed);
        var smallRow = report.Facilities.Single(x => x.FacilityId == small);
        Assert.Null(smallRow.GrossProfitPerWeek);
        Assert.True(smallRow.GrossProfitSuppressed);
        Assert.Equal(4320m, report.TotalGrossProfitPerWeek);
    }

    [Fact]
    public async Task WithoutViewRates_EveryGrossProfitIsNull_ItIsA200_AndTheCountsStay()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var facility = SeedFacility("Big", "OR", 45.5, -122.6);
        for (var i = 0; i < 6; i++)
            PlaceAt(world, Today, facility, 100);
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await Analytics().GetPlacementMap(false);

        Assert.False(report.CanViewRates);
        Assert.Null(report.TotalGrossProfitPerWeek);
        var row = Assert.Single(report.Facilities);
        Assert.Equal((6, null, false), (row.HeadsNow, row.GrossProfitPerWeek, row.GrossProfitSuppressed));
        Assert.Equal(6, report.TotalHeads);
    }

    [Fact]
    public async Task Flows_AreNullUnlessAsked_AndCountHomeStateToWorkState()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var summit = SeedFacility("Summit", "WA", 47.6, -122.3);
        for (var i = 0; i < 5; i++)
            PlaceAt(world, Today, summit, 100, homeState: "OR");
        PlaceAt(world, Today, summit, 100, homeState: "WA");

        Assert.Null((await Analytics().GetPlacementMap(false)).Flows);

        var flows = (await Analytics().GetPlacementMap(true)).Flows!;
        Assert.True(flows.Available);
        var arc = Assert.Single(flows.Arcs);
        Assert.Equal(("OR", "WA", 5), (arc.FromState, arc.ToState, arc.Count));
        Assert.Equal(1, flows.SameStateCount);
    }

    [Fact]
    public async Task Flows_AreUnavailable_WhenTooFewCliniciansHaveAHomeState()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var summit = SeedFacility("Summit", "WA", 47.6, -122.3);
        PlaceAt(world, Today, summit, 100, homeState: "OR");
        for (var i = 0; i < 4; i++)
            PlaceAt(world, Today, summit, 100);

        var flows = (await Analytics().GetPlacementMap(true)).Flows!;

        Assert.False(flows.Available);
        Assert.Equal("Only 20% of clinicians on assignment have a home state (60% needed).", flows.UnavailableReason);
        Assert.Empty(flows.Arcs);
    }
}
