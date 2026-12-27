using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 65b: the pure rules of the GP concentration treemap. Every assignment below runs the whole range at 20 an hour of margin over 36 guaranteed hours (720 a full week), unless said otherwise.</summary>
public class GpConcentrationRulesTests
{
    private static readonly DateOnly From = new(2026, 3, 2);
    private static readonly DateOnly To = From.AddDays(6);
    private static readonly Guid Cedar = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Columbia = Guid.Parse("00000000-0000-0000-0000-0000000000a2");
    private static readonly Guid Small = Guid.Parse("00000000-0000-0000-0000-0000000000a3");
    private static readonly Guid Riverside = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid Gresham = Guid.Parse("00000000-0000-0000-0000-0000000000b2");

    private static SpreadSource Source(Guid? client, Guid? facility, string? clientName = null, string? facilityName = null, decimal? pay = 50m, decimal? bill = 70m, decimal? hours = 36m, int startDay = 0, int endDay = 6)
        => new(new SpreadAssignment(Guid.NewGuid(), From.AddDays(startDay), From.AddDays(endDay), pay, bill, AssignmentRatePeriodConstants.Hourly, hours, []),
            Guid.NewGuid(), null, facility, facilityName, client, clientName, null, null, null);

    private static IEnumerable<SpreadSource> Many(int count, Guid? client, Guid? facility, string? clientName, string? facilityName, decimal? bill = 70m)
        => Enumerable.Range(0, count).Select(_ => Source(client, facility, clientName, facilityName, bill: bill));

    [Fact]
    public void ClientsAndFacilities_AreSortedByGp_WithSharesOfTheTotalAndOfTheClient()
    {
        var sources = Many(6, Cedar, Riverside, "Cedar Grove", "Riverside")                       // 6 * 720 = 4320
            .Concat(Many(5, Cedar, Gresham, "Cedar Grove", "Gresham", bill: 90m))                  // 5 * 1440 = 7200
            .Concat(Many(5, Columbia, Guid.NewGuid(), "Columbia Gorge", "Vancouver"))              // 3600
            .ToList();

        var report = GpConcentrationRules.Build(sources, From, To);

        Assert.False(report.IsSuppressed);
        Assert.Equal(16, report.AssignmentCount);
        Assert.Equal(15120m, report.TotalGp);
        Assert.Equal(["Cedar Grove", "Columbia Gorge"], report.Clients.Select(x => x.Name));
        Assert.Equal(11520m, report.Clients[0].Gp);
        Assert.Equal(0.762m, report.Clients[0].Share);
        Assert.Equal(["Gresham", "Riverside"], report.Clients[0].Facilities.Select(x => x.Name));
        Assert.Equal(0.625m, report.Clients[0].Facilities[0].ShareOfClient);
        Assert.Equal(0.375m, report.Clients[0].Facilities[1].ShareOfClient);
        Assert.Equal("Cedar Grove", report.TopClientName);
        Assert.Equal(0.762m, report.TopClientShare);
        Assert.Equal(1m, report.TopThreeShare);
    }

    [Fact]
    public void AClientUnderTheMinimum_FoldsIntoOtherClients_WithNoFacilities_AndTheCalloutNeverNamesIt()
    {
        var sources = Many(6, Cedar, Riverside, "Cedar Grove", "Riverside")
            .Concat(Many(4, Small, Guid.NewGuid(), "Tiny Clinic", "Tiny North"))
            .Concat(Many(2, Columbia, Guid.NewGuid(), "Columbia Gorge", "Vancouver"))
            .ToList();

        var report = GpConcentrationRules.Build(sources, From, To);

        Assert.Equal(["Cedar Grove", "Other clients"], report.Clients.Select(x => x.Name));
        var other = report.Clients[1];
        Assert.True(other.IsOther);
        Assert.Null(other.ClientId);
        Assert.Equal(6, other.AssignmentCount);
        Assert.Equal(6 * 720m, other.Gp);
        Assert.Empty(other.Facilities);
        Assert.DoesNotContain(report.Clients, x => x.Name is "Tiny Clinic" or "Columbia Gorge");
        Assert.Equal("Cedar Grove", report.TopClientName);
        Assert.Equal(0.5m, report.TopClientShare);
    }

    [Fact]
    public void AFacilityUnderTheMinimum_FoldsIntoOtherFacilities_InsideItsClient()
    {
        var sources = Many(5, Cedar, Riverside, "Cedar Grove", "Riverside")
            .Concat(Many(2, Cedar, Gresham, "Cedar Grove", "Gresham"))
            .Concat(Many(1, Cedar, Guid.NewGuid(), "Cedar Grove", "Hood River"))
            .ToList();

        var client = Assert.Single(GpConcentrationRules.Build(sources, From, To).Clients);

        Assert.Equal(["Riverside", "Other facilities"], client.Facilities.Select(x => x.Name));
        var other = client.Facilities[1];
        Assert.True(other.IsOther);
        Assert.Null(other.FacilityId);
        Assert.Equal(3, other.AssignmentCount);
        Assert.Equal(3 * 720m, other.Gp);
        Assert.Equal(0.375m, other.ShareOfClient);
        Assert.Equal(8, client.AssignmentCount);
    }

    [Fact]
    public void NoClient_IsLast_WhenBigEnough_AndFoldsIntoOtherClientsWhenSmall()
    {
        var big = Many(5, Cedar, Riverside, "Cedar Grove", "Riverside").Concat(Many(5, null, null, null, null)).ToList();
        var rules = GpConcentrationRules.Build(big, From, To);
        Assert.Equal(["Cedar Grove", "No client"], rules.Clients.Select(x => x.Name));
        Assert.True(rules.Clients[1].IsUnassigned);

        var small = Many(5, Cedar, Riverside, "Cedar Grove", "Riverside").Concat(Many(5, Columbia, Guid.NewGuid(), "Columbia", "V")).Concat(Many(2, null, null, null, null)).ToList();
        var folded = GpConcentrationRules.Build(small, From, To);
        Assert.Equal(["Cedar Grove", "Columbia", "Other clients"], folded.Clients.Select(x => x.Name));
        Assert.DoesNotContain(folded.Clients, x => x.IsUnassigned);
    }

    [Fact]
    public void FewerThanTheMinimumInAll_IsSuppressed_WithNoBlocksAndNoTotals()
    {
        var report = GpConcentrationRules.Build(Many(4, Cedar, Riverside, "Cedar Grove", "Riverside"), From, To);

        Assert.True(report.IsSuppressed);
        Assert.Equal(4, report.AssignmentCount);
        Assert.Null(report.TotalGp);
        Assert.Null(report.TopClientShare);
        Assert.Null(report.TopClientName);
        Assert.Empty(report.Clients);
    }

    [Fact]
    public void AssignmentsWithoutRates_AreCountedApart_AndHourlyOnesWithoutHoursToo()
    {
        var sources = Many(5, Cedar, Riverside, "Cedar Grove", "Riverside")
            .Append(Source(Cedar, Riverside, "Cedar Grove", "Riverside", pay: null, bill: null))
            .Append(Source(Cedar, Riverside, "Cedar Grove", "Riverside", hours: null))
            .Append(Source(Cedar, Riverside, "Cedar Grove", "Riverside", startDay: 30, endDay: 40))   // not in the range at all
            .ToList();

        var report = GpConcentrationRules.Build(sources, From, To);

        Assert.Equal(5, report.AssignmentCount);
        Assert.Equal(2, report.AssignmentsWithoutRates);
        Assert.Equal(3600m, report.TotalGp);
    }

    [Fact]
    public void FreeTextFacilities_GroupByTheirText()
    {
        var sources = Enumerable.Range(0, 6).Select(i => Source(Cedar, null, "Cedar Grove", null) with { FacilityText = i % 2 == 0 ? "St Luke's" : "ST LUKE'S" }).ToList();

        var client = Assert.Single(GpConcentrationRules.Build(sources, From, To).Clients);

        var facility = Assert.Single(client.Facilities);
        Assert.Equal(6, facility.AssignmentCount);
        Assert.Null(facility.FacilityId);
        Assert.StartsWith("text:", facility.Key);
    }

    [Fact]
    public void TheTotal_EqualsTheSpreadReportsTotal_AndTheSharesSumToOneWithinRounding()
    {
        var sources = Many(7, Cedar, Riverside, "Cedar Grove", "Riverside", bill: 71.37m)
            .Concat(Many(6, Columbia, Gresham, "Columbia Gorge", "Vancouver", bill: 68.13m))
            .Concat(Many(3, Small, Guid.NewGuid(), "Tiny Clinic", "Tiny North", bill: 80.01m))
            .Concat(Many(5, null, null, null, null, bill: 99.99m))
            .Select(x => x with { Assignment = x.Assignment with { Start = From.AddDays(-3), End = From.AddDays(4) } })   // a part week, so the daily shares do not divide evenly
            .ToList();

        var concentration = GpConcentrationRules.Build(sources, From, To);
        var spread = SpreadRules.Build(sources.Select(x => x.Assignment), From, To, SpreadRules.GroupByClient, (a, _) => SpreadQueries.ClientGroup(sources.Single(s => s.Assignment.Id == a.Id)));

        Assert.Equal(spread.TotalSpread, concentration.TotalGp);
        Assert.Equal(spread.AssignmentCount, concentration.AssignmentCount);
        Assert.InRange(concentration.Clients.Sum(x => x.Share), 0.998m, 1.002m);
        Assert.InRange(concentration.Clients.Sum(x => x.Gp), concentration.TotalGp!.Value - 0.05m, concentration.TotalGp.Value + 0.05m);
        foreach (var client in concentration.Clients.Where(x => x.Facilities.Count > 0))
            Assert.InRange(client.Facilities.Sum(x => x.ShareOfClient), 0.998m, 1.002m);
    }

    [Fact]
    public void TopThree_AddsTheThreeBiggestNamedClients()
    {
        var sources = Many(5, Cedar, Riverside, "A", "a").Concat(Many(5, Columbia, Gresham, "B", "b", bill: 90m)).Concat(Many(5, Small, Guid.NewGuid(), "C", "c", bill: 110m)).Concat(Many(5, Guid.NewGuid(), Guid.NewGuid(), "D", "d", bill: 130m)).ToList();

        var report = GpConcentrationRules.Build(sources, From, To);

        Assert.Equal(["D", "C", "B", "A"], report.Clients.Select(x => x.Name));
        var total = report.TotalGp!.Value;
        Assert.Equal(Math.Round((report.Clients[0].Gp + report.Clients[1].Gp + report.Clients[2].Gp) / total, 3, MidpointRounding.AwayFromZero), report.TopThreeShare);
    }
}
