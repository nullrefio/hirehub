using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 67c: the pure rules of the retention report. Cohort months come from the earliest start, a cell counts anyone covering a day of the month, the triangle stops at the current month, small cohorts show only the flag, and the redeploy window is 30 days after the end.</summary>
public class RetentionRulesTests
{
    private static readonly DateOnly Today = new(2026, 9, 30);
    private static readonly IReadOnlyDictionary<Guid, string> NoNames = new Dictionary<Guid, string>();

    private static RetentionAssignment A(string person, DateOnly start, DateOnly end, Guid? recruiter = null, string? specialty = null, Guid? id = null)
        => new(id ?? Guid.NewGuid(), person, Guid.NewGuid(), start, end, recruiter, specialty);

    /// <summary>Five different people starting on the same day for the same length, so the cohort is large enough to show.</summary>
    private static List<RetentionAssignment> Five(DateOnly start, DateOnly end, string prefix = "p")
        => Enumerable.Range(0, 5).Select(i => A($"{prefix}{i}", start, end)).ToList();

    [Fact]
    public void ACohort_IsTheMonthOfTheEarliestStart_FirstOrLastDayAlike()
    {
        var list = new List<RetentionAssignment>();
        list.AddRange(Enumerable.Range(0, 3).Select(i => A($"first{i}", new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 20))));
        list.AddRange(Enumerable.Range(0, 3).Select(i => A($"last{i}", new DateOnly(2026, 5, 31), new DateOnly(2026, 6, 20))));
        list.AddRange(Enumerable.Range(0, 5).Select(i => A($"june{i}", new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30))));

        var cohorts = RetentionRules.Cohorts(list, Today, 12);

        Assert.Equal([new DateOnly(2026, 5, 1), new DateOnly(2026, 6, 1)], cohorts.Select(x => x.CohortMonth));
        Assert.Equal(6, cohorts[0].Size);
        Assert.Equal(5, cohorts[1].Size);
    }

    [Fact]
    public void ACellIsTheShareCovering_AtLeastADayOfTheMonth_SoAGapMonthAndALaterReturnBothShow()
    {
        // Five people start in March for one month; two of them come back in June.
        var list = Five(new DateOnly(2026, 3, 5), new DateOnly(2026, 3, 31));
        list.Add(A("p0", new DateOnly(2026, 6, 10), new DateOnly(2026, 7, 10)));
        list.Add(A("p1", new DateOnly(2026, 6, 30), new DateOnly(2026, 8, 31)));

        var cohort = Assert.Single(RetentionRules.Cohorts(list, Today, 12));
        var rates = cohort.Cells.ToDictionary(x => x.Offset, x => (x.Retained, x.Rate));

        Assert.Equal((5, 1m), rates[0]);
        Assert.Equal((0, 0m), rates[1]); // April: a gap
        Assert.Equal((0, 0m), rates[2]); // May: a gap
        Assert.Equal((2, 0.4m), rates[3]); // June: p0 from the 10th, p1 only on the 30th
        Assert.Equal((2, 0.4m), rates[4]);
        Assert.Equal((1, 0.2m), rates[5]); // August: only p1
        Assert.Equal((0, 0m), rates[6]);
    }

    [Fact]
    public void TheTriangleStopsAtToday_AndTheCurrentMonthIsPartial()
    {
        var list = Five(new DateOnly(2026, 8, 1), new DateOnly(2026, 12, 31)); // booked months ahead

        var cohort = Assert.Single(RetentionRules.Cohorts(list, Today, 12));

        Assert.Equal([0, 1], cohort.Cells.Select(x => x.Offset));
        Assert.Equal([false, true], cohort.Cells.Select(x => x.IsPartial));
        Assert.All(cohort.Cells, x => Assert.Equal(1m, x.Rate));
    }

    [Fact]
    public void OnlyTheLastNMonthsAreCohorts_TheCurrentOneIncluded_AndAFutureFirstStartIsNone()
    {
        var list = new List<RetentionAssignment>();
        list.AddRange(Five(new DateOnly(2025, 9, 15), new DateOnly(2025, 12, 1), "old"));    // 13 months back: outside a 12-month window
        list.AddRange(Five(new DateOnly(2025, 10, 15), new DateOnly(2025, 12, 1), "edge"));   // 12 months back inclusive of the current: the first cohort
        list.AddRange(Five(new DateOnly(2026, 9, 2), new DateOnly(2026, 12, 1), "now"));
        list.AddRange(Five(new DateOnly(2026, 10, 2), new DateOnly(2026, 12, 1), "future"));

        var cohorts = RetentionRules.Cohorts(list, Today, 12);

        Assert.Equal([new DateOnly(2025, 10, 1), new DateOnly(2026, 9, 1)], cohorts.Select(x => x.CohortMonth));
        Assert.Equal(12, cohorts[0].Cells.Count); // offsets 0..11
        Assert.Single(cohorts[1].Cells);
    }

    [Fact]
    public void ACohortUnderTheMinimum_HasNoSizeAndNoCells()
    {
        var list = Enumerable.Range(0, 4).Select(i => A($"p{i}", new DateOnly(2026, 4, 1), new DateOnly(2026, 8, 1))).ToList();

        var cohort = Assert.Single(RetentionRules.Cohorts(list, Today, 12));

        Assert.True(cohort.IsSuppressed);
        Assert.Null(cohort.Size);
        Assert.Empty(cohort.Cells);
    }

    [Fact]
    public void APersonIsOneByTheirKey_SoTwoCandidateRowsWithTheSameEmailAreOneClinician()
    {
        // Five people, one of whom is two candidate rows (same key): the cohort has five, not six.
        var list = Five(new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
        list.Add(A("p0", new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30)));

        var cohort = Assert.Single(RetentionRules.Cohorts(list, Today, 12));

        Assert.Equal(5, cohort.Size);
        Assert.Equal(1, cohort.Cells.Single(x => x.Offset == 2).Retained);
    }

    [Fact]
    public void ARedeployIsAnotherStartWithinThirtyDaysOfTheEnd_Day30Counts_Day31DoesNot()
    {
        var end = new DateOnly(2026, 6, 30);
        var list = new List<RetentionAssignment>();
        for (var i = 0; i < 3; i++)
            list.Add(A($"in{i}", new DateOnly(2026, 4, 1), end));
        list.Add(A("edge", new DateOnly(2026, 4, 1), end));
        list.Add(A("late", new DateOnly(2026, 4, 1), end));
        list.Add(A("in0", end.AddDays(1), end.AddDays(90)));
        list.Add(A("in1", end.AddDays(15), end.AddDays(90)));
        list.Add(A("in2", end.AddDays(5), end.AddDays(90)));
        list.Add(A("edge", end.AddDays(30), end.AddDays(90)));
        list.Add(A("late", end.AddDays(31), end.AddDays(90)));

        var result = RetentionRules.RedeployRate(list, Today, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), NoNames);

        Assert.Equal((5, 4, 0.8m, false), (result.Overall.Ended, result.Overall.Redeployed, result.Overall.Rate, result.Overall.IsSuppressed));
    }

    [Fact]
    public void AnExtensionIsTheSameRow_SoItIsNotARedeploy_AndANeverEndedAssignmentIsNotCounted()
    {
        // Five rows that ran 13 weeks and were extended: the extension moved End, nothing else started.
        var list = Enumerable.Range(0, 5).Select(i => A($"p{i}", new DateOnly(2026, 3, 1), new DateOnly(2026, 6, 20))).ToList();
        list.Add(A("running", new DateOnly(2026, 8, 1), Today.AddDays(30))); // not ended yet
        list.Add(A("endsToday", new DateOnly(2026, 8, 1), Today));            // End < today is required

        var result = RetentionRules.RedeployRate(list, Today, new DateOnly(2026, 6, 1), Today, NoNames);

        Assert.Equal((5, 0, 0m), (result.Overall.Ended, result.Overall.Redeployed, result.Overall.Rate));
    }

    [Fact]
    public void AnEndedAssignmentsRangeIsByItsEndDate()
    {
        var list = Five(new DateOnly(2026, 1, 1), new DateOnly(2026, 5, 31));

        Assert.Equal(0, RetentionRules.RedeployRate(list, Today, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), NoNames).Overall.Ended);
        Assert.Equal(5, RetentionRules.RedeployRate(list, Today, new DateOnly(2026, 5, 31), new DateOnly(2026, 6, 30), NoNames).Overall.Ended);
    }

    [Fact]
    public void RedeployRows_GroupByRecruiterAndSpecialty_UnassignedAndUnknownApart_AndSmallRowsKeepOnlyTheirEnded()
    {
        var rita = Guid.NewGuid();
        var list = new List<RetentionAssignment>();
        for (var i = 0; i < 6; i++)
        {
            list.Add(A($"r{i}", new DateOnly(2026, 3, 1), new DateOnly(2026, 6, 1), rita, "ICU"));
            if (i < 3)
                list.Add(A($"r{i}", new DateOnly(2026, 6, 10), new DateOnly(2026, 8, 1), rita, "ICU"));
        }

        for (var i = 0; i < 2; i++)
            list.Add(A($"u{i}", new DateOnly(2026, 3, 1), new DateOnly(2026, 6, 1)));

        var result = RetentionRules.RedeployRate(list, Today, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), new Dictionary<Guid, string> { [rita] = "Rita User" });

        Assert.Equal(["Rita User", "Unassigned"], result.ByRecruiter.Select(x => x.Label));
        Assert.Equal((rita.ToString(), 6, 3, 0.5m, false), (result.ByRecruiter[0].Key, result.ByRecruiter[0].Ended, result.ByRecruiter[0].Redeployed, result.ByRecruiter[0].Rate, result.ByRecruiter[0].IsSuppressed));
        Assert.Equal((null, 2, null, null, true), (result.ByRecruiter[1].Key, result.ByRecruiter[1].Ended, result.ByRecruiter[1].Redeployed, result.ByRecruiter[1].Rate, result.ByRecruiter[1].IsSuppressed));
        Assert.Equal(["ICU", "Unknown"], result.BySpecialty.Select(x => x.Label));
        Assert.Equal("ICU", result.BySpecialty[0].Key);
    }

    [Fact]
    public void TheSummary_NamesTheLatestCohortWithACompleteMonthThree_AndTheRedeployShare()
    {
        var list = new List<RetentionAssignment>();
        // May cohort of 5: four of them are on assignment in August (month 3).
        list.AddRange(Enumerable.Range(0, 5).Select(i => A($"m{i}", new DateOnly(2026, 5, 4), i < 4 ? new DateOnly(2026, 8, 31) : new DateOnly(2026, 5, 31))));

        var report = RetentionRules.Build(list, Today, 12, new DateOnly(2025, 10, 1), Today, NoNames);

        Assert.StartsWith("Of clinicians who first started in May, 80% were still on assignment or re-placed three months later.", report.Summary);
        Assert.Equal((12, 30, 5), (report.Months, report.WindowDays, report.MinimumSampleSize));
        Assert.Equal(Today, report.Today);
    }

    [Fact]
    public void AnEmptyTenant_SaysThereIsNotEnoughData()
    {
        var report = RetentionRules.Build([], Today, 12, new DateOnly(2025, 10, 1), Today, NoNames);

        Assert.Empty(report.Cohorts);
        Assert.Contains("withheld", report.Summary);
        Assert.True(report.Redeploy.IsSuppressed);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(24, false)]
    [InlineData(25, true)]
    public void MonthsAreThreeToTwentyFour(int months, bool fails)
    {
        if (!fails)
        {
            RetentionRules.ValidateMonths(months);
            return;
        }

        var ex = Assert.Throws<CodedUnprocessableException>(() => RetentionRules.ValidateMonths(months));
        Assert.Equal("invalid_months", ex.Code);
    }
}
