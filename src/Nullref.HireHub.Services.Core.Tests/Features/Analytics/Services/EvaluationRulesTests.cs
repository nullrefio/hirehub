using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 67b: the pure rules of the evaluation report. Facilities are ranked by average rating with small facilities last and only their N; the Do Not Return rate is per recruiter, "Unassigned" apart; rates round as documented.</summary>
public class EvaluationRulesTests
{
    private static readonly DateOnly From = new(2025, 11, 1);
    private static readonly DateOnly To = new(2026, 10, 31);
    private static readonly Guid StMarys = Guid.NewGuid();
    private static readonly Guid Oak = Guid.NewGuid();
    private static readonly Guid Pine = Guid.NewGuid();

    private static EvaluationRow Eval(Guid? facility, string? name, int? rating, bool? wouldRehire = null, bool dnr = false, string? client = "Mercy Health")
        => new(Guid.NewGuid(), facility, name, client, rating, wouldRehire, dnr);

    private static List<EvaluationRow> Many(Guid facility, string name, params int[] ratings)
        => ratings.Select(x => Eval(facility, name, x)).ToList();

    private static DnrPlacementRow Placement(string? recruiter, string label, bool dnr = false) => new(Guid.NewGuid(), recruiter, label, dnr);

    private static List<DnrPlacementRow> Placements(string? recruiter, string label, int count, int dnr = 0)
        => Enumerable.Range(0, count).Select(i => Placement(recruiter, label, i < dnr)).ToList();

    [Fact]
    public void AFacility_ShowsItsAverageToOneDecimal_ItsWouldRehireShare_AndItsDoNotReturnCount()
    {
        var rows = new List<EvaluationRow>
        {
            Eval(StMarys, "St. Mary's", 5, true), Eval(StMarys, "St. Mary's", 4, true), Eval(StMarys, "St. Mary's", 4, false), Eval(StMarys, "St. Mary's", 3, null, dnr: true), Eval(StMarys, "St. Mary's", 5, true),
        };

        var row = Assert.Single(EvaluationRules.Facilities(rows, 5));

        Assert.Equal((5, 4.2m, 0.75m, 1, false), (row.RatedCount, row.AverageRating, row.WouldRehireRate, row.DoNotReturnCount, row.IsSuppressed));
        Assert.Equal("Mercy Health", row.ClientName);
        Assert.Equal(StMarys, row.FacilityId);
    }

    [Fact]
    public void SmallN_IsOnTheRatedCount_AFacilityUnderTheMinimumKeepsOnlyItsN_AndEveryOtherFieldIsNull()
    {
        var rows = Many(StMarys, "St. Mary's", 5, 5, 5, 5);
        rows.Add(Eval(StMarys, "St. Mary's", null, true, dnr: true)); // an unrated evaluation does not count towards N

        var row = Assert.Single(EvaluationRules.Facilities(rows, 5));

        Assert.True(row.IsSuppressed);
        Assert.Equal(4, row.RatedCount);
        Assert.Null(row.AverageRating);
        Assert.Null(row.WouldRehireRate);
        Assert.Null(row.DoNotReturnCount);
    }

    [Fact]
    public void TheMinimumItself_IsEnough()
        => Assert.False(Assert.Single(EvaluationRules.Facilities(Many(Oak, "Oak", 3, 3, 3, 3, 3), 5)).IsSuppressed);

    [Fact]
    public void FacilitiesAreSortedByAverageDescending_SuppressedRowsLast_TiesByNThenName()
    {
        var rows = new List<EvaluationRow>();
        rows.AddRange(Many(StMarys, "St. Mary's", 4, 4, 4, 4, 4));      // 4.0, N 5
        rows.AddRange(Many(Oak, "Oak Valley", 5, 5, 5, 5, 5, 3));       // 4.7, N 6
        rows.AddRange(Many(Pine, "Pine Ridge", 4, 4, 4, 4, 4, 4));      // 4.0, N 6 (ties with St. Mary's, more ratings first)
        rows.AddRange(Many(Guid.NewGuid(), "Tiny", 5, 5));              // suppressed, whatever its average

        var order = EvaluationRules.Facilities(rows, 5).Select(x => x.FacilityName).ToList();

        Assert.Equal(["Oak Valley", "Pine Ridge", "St. Mary's", "Tiny"], order);
    }

    [Fact]
    public void EvaluationsWithNoFacilityShareOneUnknownFacilityRow()
    {
        var rows = Enumerable.Range(0, 5).Select(_ => Eval(null, null, 4, client: null)).ToList();

        var row = Assert.Single(EvaluationRules.Facilities(rows, 5));

        Assert.Null(row.FacilityId);
        Assert.Equal("Unknown facility", row.FacilityName);
        Assert.Null(row.ClientName);
        Assert.Equal(5, row.RatedCount);
    }

    [Fact]
    public void WouldRehire_IsTheShareOfYesAmongThoseWhoAnswered_AndNullWhenNobodyDid()
    {
        var answered = new List<EvaluationRow> { Eval(Oak, "Oak", 5, true), Eval(Oak, "Oak", 5, false), Eval(Oak, "Oak", 5), Eval(Oak, "Oak", 5), Eval(Oak, "Oak", 5, true) };
        var none = Many(Pine, "Pine", 4, 4, 4, 4, 4);

        Assert.Equal(0.667m, Assert.Single(EvaluationRules.Facilities(answered, 5)).WouldRehireRate);
        Assert.Null(Assert.Single(EvaluationRules.Facilities(none, 5)).WouldRehireRate);
    }

    [Fact]
    public void ADoNotReturn_CountsEvenAfterItWasCleared_BecauseTheFlagIsWhetherItWasEverSet()
    {
        var rows = Many(Oak, "Oak", 4, 4, 4, 4);
        rows.Add(Eval(Oak, "Oak", 4, dnr: true));

        Assert.Equal(1, Assert.Single(EvaluationRules.Facilities(rows, 5)).DoNotReturnCount);
    }

    [Fact]
    public void TheRecruiterRate_IsDoNotReturnPlacementsOverPlacements_UnassignedLast_SuppressedBeforeIt()
    {
        var rita = Guid.NewGuid().ToString();
        var sam = Guid.NewGuid().ToString();
        var tia = Guid.NewGuid().ToString();
        var rows = new List<DnrPlacementRow>();
        rows.AddRange(Placements(rita, "Rita User", 10, dnr: 1));   // 10%
        rows.AddRange(Placements(sam, "Sam User", 8, dnr: 4));      // 50%
        rows.AddRange(Placements(tia, "Tia User", 3, dnr: 3));      // under the minimum
        rows.AddRange(Placements(null, "Unassigned", 6, dnr: 6));   // 100%, but Unassigned is its own row after the named recruiters

        var result = EvaluationRules.Recruiters(rows, 5);

        Assert.Equal(["Sam User", "Rita User", "Tia User", "Unassigned"], result.Select(x => x.Name));
        Assert.Equal((8, 4, 0.5m), (result[0].Placements, result[0].DoNotReturns, result[0].Rate));
        Assert.Equal(0.1m, result[1].Rate);
        Assert.True(result[2].IsSuppressed);
        Assert.Equal((3, null, null), (result[2].Placements, result[2].DoNotReturns, result[2].Rate));
        Assert.Null(result[3].RecruiterUserId);
        Assert.Equal(1m, result[3].Rate);
    }

    [Fact]
    public void TheRecruiterKey_BecomesTheUserId()
    {
        var id = Guid.NewGuid();

        var row = Assert.Single(EvaluationRules.Recruiters(Placements(id.ToString(), "Rita User", 5), 5));

        Assert.Equal(id, row.RecruiterUserId);
    }

    [Fact]
    public void TheSummary_SaysTheCountsAndAverages_AndWithholdsWhatIsUnderTheMinimum()
    {
        var rows = new List<EvaluationRow>();
        rows.AddRange(Many(Oak, "Oak", 5, 5, 4, 4, 4));
        rows.AddRange(Many(Pine, "Pine", 3, 3, 3, 3, 3));
        var report = EvaluationRules.Build(rows, Placements(Guid.NewGuid().ToString(), "Rita User", 20, dnr: 2), From, To);

        Assert.Equal("10 ratings across 2 facilities, 3.7 on average. 2 of 20 placements (10.0%) ended up Do Not Return.", report.Summary);
        Assert.Equal((From, To, 5), (report.From, report.To, report.MinimumSampleSize));

        var small = EvaluationRules.Build(Many(Oak, "Oak", 5, 5), Placements(null, "Unassigned", 2), From, To);
        Assert.Equal("Fewer than 5 ratings were recorded in this range (2), so averages are withheld. Fewer than 5 placements started in this range (2), so the Do Not Return rate is withheld.", small.Summary);
        Assert.Contains("Do Not Return", small.Summary);
        Assert.Empty(EvaluationRules.Build([], [], From, To).Facilities);
    }

    [Fact]
    public void TheSummary_MentionsWouldRehire_OnlyWhenEnoughFacilitiesAnswered()
    {
        var rows = Enumerable.Range(0, 5).Select(i => Eval(Oak, "Oak", 4, i != 0)).ToList();

        var summary = EvaluationRules.Build(rows, [], From, To).Summary;

        Assert.StartsWith("5 ratings across 1 facility, 4.0 on average; the facility would take the clinician back in 80% of answers.", summary);
    }
}
