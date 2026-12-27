using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 68d: the placement map's pure rules (rows, ending band, GP suppression, flows). No database.</summary>
public class PlacementMapRulesTests
{
    private static readonly DateOnly Today = new(2026, 9, 30);
    private static readonly IZipCentroids Centroids = ZipCentroids.Shared;
    private static readonly Guid Riverside = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Summit = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid NoPoint = Guid.Parse("00000000-0000-0000-0000-0000000000a3");

    private static PlacementFacilityRow Facility(Guid id, string name, string? state, double? lat = null, double? lon = null, string? zip = null)
        => new(id, name, Guid.NewGuid(), "Client", state, lat, lon, zip);

    private static PlacementAssignmentRow Person(Guid? facility, int endsInDays, Guid? candidate = null, string? home = null)
        => new(Guid.NewGuid(), candidate ?? Guid.NewGuid(), facility, Today.AddDays(endsInDays), home, null);

    private static PlacementMapSource Source(IEnumerable<PlacementAssignmentRow> assignments, IEnumerable<PlacementOpeningRow>? openings = null, params PlacementFacilityRow[] facilities)
        => new(assignments.ToList(), (openings ?? []).ToList(), facilities);

    private static readonly Func<PlacementAssignmentRow, decimal> Hundred = _ => 100m;

    [Theory]
    [InlineData(-1, PlacementEndingBandConstants.Within14Days)]
    [InlineData(0, PlacementEndingBandConstants.Within14Days)]
    [InlineData(14, PlacementEndingBandConstants.Within14Days)]
    [InlineData(15, PlacementEndingBandConstants.Within30Days)]
    [InlineData(30, PlacementEndingBandConstants.Within30Days)]
    [InlineData(31, PlacementEndingBandConstants.Later)]
    public void TheEndingBand_BreaksAt14And30Days(int days, PlacementEndingBandConstants expected)
        => Assert.Equal(expected, PlacementMapRules.BandOf(Today.AddDays(days), Today));

    [Fact]
    public void NobodyOnAssignment_IsNoneOnAssignment()
        => Assert.Equal(PlacementEndingBandConstants.NoneOnAssignment, PlacementMapRules.BandOf(null, Today));

    [Fact]
    public void HeadsAreCountedOncePerCandidatePerFacility_AndTheSoonestEndWins()
    {
        var person = Guid.NewGuid();
        var source = Source(
            [Person(Riverside, 40, person), Person(Riverside, 10, person), Person(Riverside, 20)],
            null,
            Facility(Riverside, "Riverside", "OR", 45.5, -122.6));

        var report = PlacementMapRules.Build(source, Today, Centroids, null);

        var row = Assert.Single(report.Facilities);
        Assert.Equal(2, row.HeadsNow);
        Assert.Equal(Today.AddDays(10), row.SoonestEndDate);
        Assert.Equal(PlacementEndingBandConstants.Within14Days, row.EndingBand);
        Assert.Equal(2, report.TotalHeads);
        Assert.Equal(0, report.UnmappedFacilityCount);
        Assert.Equal((45.5, -122.6), (row.Latitude, row.Longitude));
    }

    [Fact]
    public void AFacilityWithOnlyOpenOrders_IsARowWithNoHeads()
    {
        var source = Source([], [new PlacementOpeningRow(Guid.NewGuid(), Summit), new PlacementOpeningRow(Guid.NewGuid(), Summit)], Facility(Summit, "Summit", "WA", 47.6, -122.3));

        var report = PlacementMapRules.Build(source, Today, Centroids, Hundred);

        var row = Assert.Single(report.Facilities);
        Assert.Equal((0, 2, PlacementEndingBandConstants.NoneOnAssignment, null), (row.HeadsNow, row.OpenOpenings, row.EndingBand, row.SoonestEndDate));
        Assert.Null(row.GrossProfitPerWeek);
        Assert.False(row.GrossProfitSuppressed);
        Assert.Equal((0, 2), (report.TotalHeads, report.TotalOpenOpenings));
    }

    [Fact]
    public void AssignmentsAndOpeningsWithNoFacility_GoToOneNoFacilityRecordedRow_Last_AndAreUnmapped()
    {
        var source = Source(
            [Person(null, 50), Person(Riverside, 50), Person(Riverside, 50)],
            [new PlacementOpeningRow(Guid.NewGuid(), null)],
            Facility(Riverside, "Riverside", "OR", 45.5, -122.6));

        var report = PlacementMapRules.Build(source, Today, Centroids, null);

        Assert.Equal(["Riverside", PlacementMapRules.NoFacilityName], report.Facilities.Select(x => x.Name));
        var none = report.Facilities[1];
        Assert.Null(none.FacilityId);
        Assert.Null(none.State);
        Assert.Null(none.Latitude);
        Assert.Equal((1, 1), (none.HeadsNow, none.OpenOpenings));
        Assert.Equal(1, report.UnmappedFacilityCount);
    }

    [Fact]
    public void AFacilityWithoutAPoint_IsListedAndCounted_NeverPlaced_ButItsZipGivesAPoint()
    {
        var mobile = Facility(NoPoint, "Mobile Clinic Unit", "OR");
        var byZip = Facility(Summit, "Summit by ZIP", "OR", zip: "97201");
        var source = Source([Person(NoPoint, 20), Person(Summit, 20)], null, mobile, byZip);

        var report = PlacementMapRules.Build(source, Today, Centroids, null);

        var unmapped = report.Facilities.Single(x => x.FacilityId == NoPoint);
        Assert.Null(unmapped.Latitude);
        Assert.Null(unmapped.Longitude);
        var mapped = report.Facilities.Single(x => x.FacilityId == Summit);
        Assert.NotNull(mapped.Latitude);
        Assert.InRange(mapped.Latitude!.Value, 45, 46);
        Assert.Equal(1, report.UnmappedFacilityCount);
    }

    [Fact]
    public void FacilitiesAreOrderedByHeads_ThenOpenOrders_ThenName()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();
        var source = Source(
            [Person(b, 20), Person(b, 20), Person(a, 20), Person(c, 20)],
            [new PlacementOpeningRow(Guid.NewGuid(), c)],
            Facility(a, "Alpha", "OR", 1, 1), Facility(b, "Beta", "OR", 1, 1), Facility(c, "Gamma", "OR", 1, 1));

        var report = PlacementMapRules.Build(source, Today, Centroids, null);

        Assert.Equal(["Beta", "Gamma", "Alpha"], report.Facilities.Select(x => x.Name));
    }

    [Fact]
    public void GrossProfit_IsWithheldUnderFiveAssignments_ShownAtFive_AndTheTotalNeedsFiveOnTheWholeMap()
    {
        var four = Enumerable.Range(0, 4).Select(_ => Person(Riverside, 20));
        var five = Enumerable.Range(0, 5).Select(_ => Person(Summit, 20));
        var facilities = new[] { Facility(Riverside, "Riverside", "OR", 1, 1), Facility(Summit, "Summit", "WA", 1, 1) };

        var both = PlacementMapRules.Build(Source(four.Concat(five), null, facilities), Today, Centroids, Hundred);
        Assert.True(both.CanViewRates);
        var small = both.Facilities.Single(x => x.FacilityId == Riverside);
        Assert.Null(small.GrossProfitPerWeek);
        Assert.True(small.GrossProfitSuppressed);
        var big = both.Facilities.Single(x => x.FacilityId == Summit);
        Assert.Equal(500m, big.GrossProfitPerWeek);
        Assert.False(big.GrossProfitSuppressed);
        Assert.Equal(900m, both.TotalGrossProfitPerWeek);

        var few = PlacementMapRules.Build(Source(four, null, facilities), Today, Centroids, Hundred);
        Assert.Null(few.TotalGrossProfitPerWeek);
        Assert.True(few.Facilities.Single().GrossProfitSuppressed);
    }

    [Fact]
    public void WithoutAMoneyFunction_NoGrossProfitIsSet_AndNothingIsFlaggedSuppressed()
    {
        var source = Source(Enumerable.Range(0, 6).Select(_ => Person(Summit, 20)), null, Facility(Summit, "Summit", "WA", 1, 1));

        var report = PlacementMapRules.Build(source, Today, Centroids, null);

        Assert.False(report.CanViewRates);
        Assert.Null(report.TotalGrossProfitPerWeek);
        Assert.All(report.Facilities, x => Assert.Equal((null, false), (x.GrossProfitPerWeek, x.GrossProfitSuppressed)));
    }

    private static PlacementMapSource Clinicians(int withHome, int withoutHome, string homeState = "OR", string workState = "WA")
    {
        var work = Facility(Summit, "Summit", workState, 1, 1);
        var people = Enumerable.Range(0, withHome).Select(_ => Person(Summit, 20, home: homeState))
            .Concat(Enumerable.Range(0, withoutHome).Select(_ => Person(Summit, 20)));
        return Source(people, null, work);
    }

    [Fact]
    public void Flows_AreOfferedAtSixtyPercentCoverage_NotAtFiftyNine()
    {
        var below = PlacementMapRules.Flows(Clinicians(59, 41));
        Assert.False(below.Available);
        Assert.Equal(0.59m, below.HomeStateCoverage);
        Assert.Equal("Only 59% of clinicians on assignment have a home state (60% needed).", below.UnavailableReason);
        Assert.Empty(below.Arcs);

        var atLine = PlacementMapRules.Flows(Clinicians(60, 40));
        Assert.True(atLine.Available);
        Assert.Null(atLine.UnavailableReason);
        Assert.Equal(0.6m, atLine.HomeStateCoverage);
    }

    [Fact]
    public void Flows_ForNobodyOnAssignment_AreUnavailable()
    {
        var flows = PlacementMapRules.Flows(Source([], null));

        Assert.False(flows.Available);
        Assert.Equal(0m, flows.HomeStateCoverage);
        Assert.Equal("Nobody is on assignment today.", flows.UnavailableReason);
    }

    [Fact]
    public void Flows_DrawArcsOfFiveOrMore_CountSmallerOnesAsWithheld_AndKeepSameStateOutOfTheArcs()
    {
        var wa = Facility(Summit, "Summit", "WA", 1, 1);
        var or = Facility(Riverside, "Riverside", "OR", 1, 1);
        var people = new List<PlacementAssignmentRow>();
        people.AddRange(Enumerable.Range(0, 5).Select(_ => Person(Summit, 20, home: "OR")));      // OR -> WA: 5, drawn
        people.AddRange(Enumerable.Range(0, 4).Select(_ => Person(Summit, 20, home: "ID")));      // ID -> WA: 4, withheld
        people.AddRange(Enumerable.Range(0, 7).Select(_ => Person(Riverside, 20, home: "or")));   // same state (case-insensitive), a number
        people.AddRange(Enumerable.Range(0, 6).Select(_ => Person(Riverside, 20, home: "TX")));   // TX -> OR: 6, drawn

        var flows = PlacementMapRules.Flows(Source(people, null, wa, or));

        Assert.True(flows.Available);
        Assert.Equal(1m, flows.HomeStateCoverage);
        Assert.Equal([("TX", "OR", 6), ("OR", "WA", 5)], flows.Arcs.Select(x => (x.FromState, x.ToState, x.Count)));
        Assert.Equal(7, flows.SameStateCount);
        Assert.Equal(1, flows.WithheldArcCount);
    }

    [Fact]
    public void Flows_CountAClinicianOnce_EvenWithTwoAssignments()
    {
        var person = Guid.NewGuid();
        var people = new List<PlacementAssignmentRow> { Person(Summit, 20, person, "OR"), Person(Summit, 40, person, "OR") };
        people.AddRange(Enumerable.Range(0, 4).Select(_ => Person(Summit, 20, home: "OR")));

        var flows = PlacementMapRules.Flows(Source(people, null, Facility(Summit, "Summit", "WA", 1, 1)));

        Assert.Equal([("OR", "WA", 5)], flows.Arcs.Select(x => (x.FromState, x.ToState, x.Count)));
    }
}
