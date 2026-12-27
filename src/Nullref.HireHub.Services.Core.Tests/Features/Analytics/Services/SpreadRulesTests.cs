using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 62a: the pure rules of the gross-profit roll-up, without a database. <see cref="Monday"/> is 2026-03-02, a Monday; a full Monday-to-Sunday week of a running assignment is exactly its weekly margin,
/// a part week is pro-rated by days, and a rate change recorded at an extension applies from the day after the end date the assignment had.
/// </summary>
public class SpreadRulesTests
{
    private static readonly DateOnly Monday = new(2026, 3, 2);
    private const AssignmentRatePeriodConstants Hourly = AssignmentRatePeriodConstants.Hourly;
    private const AssignmentRatePeriodConstants Weekly = AssignmentRatePeriodConstants.Weekly;

    private static SpreadAssignment Assignment(int startDay, int endDay, decimal? pay, decimal? bill, AssignmentRatePeriodConstants? period = Hourly, decimal? hours = 36m, params SpreadRateChange[] changes)
        => new(Guid.NewGuid(), Monday.AddDays(startDay), Monday.AddDays(endDay), pay, bill, period, hours, changes);

    // ---- the weekly margin and the period

    [Fact]
    public void AnHourlyWeek_IsBillMinusPayTimesTheGuaranteedHours()
    {
        var (spread, days) = SpreadRules.SpreadIn(Assignment(0, 27, 50m, 70m), Monday, Monday.AddDays(6));

        Assert.Equal(720m, spread);
        Assert.Equal(7, days);
    }

    [Fact]
    public void AWeeklyWeek_IsBillMinusPay_WithOrWithoutHours()
    {
        Assert.Equal(500m, SpreadRules.SpreadIn(Assignment(0, 27, 2000m, 2500m, Weekly, 36m), Monday, Monday.AddDays(6)).Spread);
        Assert.Equal(500m, SpreadRules.SpreadIn(Assignment(0, 27, 2000m, 2500m, Weekly, null), Monday, Monday.AddDays(6)).Spread);
    }

    [Fact]
    public void AnHourlyRateWithoutHours_OrAnAssignmentWithoutRates_EarnsNothing()
    {
        Assert.Equal((0m, 0), SpreadRules.SpreadIn(Assignment(0, 27, 50m, 70m, Hourly, null), Monday, Monday.AddDays(6)));
        Assert.Equal((0m, 0), SpreadRules.SpreadIn(Assignment(0, 27, null, null), Monday, Monday.AddDays(6)));
        Assert.Equal((0m, 0), SpreadRules.SpreadIn(Assignment(0, 27, 50m, 70m, null), Monday, Monday.AddDays(6)));
    }

    [Fact]
    public void WeeklyMargin_IsTheMarginOverOneWeek()
    {
        Assert.Equal(AssignmentRules.Margin(50m, 70m, Hourly, 36m, Monday, Monday.AddDays(6)).PerAssignment, AssignmentRules.WeeklyMargin(50m, 70m, Hourly, 36m));
        Assert.Equal(500m, AssignmentRules.WeeklyMargin(2000m, 2500m, Weekly, null));
        Assert.Null(AssignmentRules.WeeklyMargin(50m, 70m, Hourly, null));
        Assert.Equal(2520m, AssignmentRules.WeeklyBill(70m, Hourly, 36m));
        Assert.Equal(2500m, AssignmentRules.WeeklyBill(2500m, Weekly, null));
        Assert.Null(AssignmentRules.WeeklyBill(70m, Hourly, null));
    }

    // ---- active days

    [Fact]
    public void ThePartOfAWeekBeforeTheStartAndAfterTheEnd_IsNotCounted()
    {
        // Starts on the Wednesday (day 2) and ends on the Friday of the next week (day 11): 5 days in week one, 5 in week two.
        var assignment = Assignment(2, 11, 50m, 70m);

        var weekOne = SpreadRules.SpreadIn(assignment, Monday, Monday.AddDays(6));
        var weekTwo = SpreadRules.SpreadIn(assignment, Monday.AddDays(7), Monday.AddDays(13));

        Assert.Equal(5, weekOne.Days);
        Assert.Equal(Math.Round(720m * 5 / 7, 2), weekOne.Spread);
        Assert.Equal(5, weekTwo.Days);
        Assert.Equal(weekOne.Spread, weekTwo.Spread);
    }

    [Fact]
    public void TheEndDateAndTheStartDate_AreBothWorkedDays()
    {
        var oneDay = Assignment(3, 3, 50m, 70m);

        Assert.Equal(1, SpreadRules.SpreadIn(oneDay, Monday, Monday.AddDays(6)).Days);
        Assert.Equal(0, SpreadRules.SpreadIn(oneDay, Monday.AddDays(4), Monday.AddDays(8)).Days);
    }

    // ---- a rate change mid-assignment

    [Fact]
    public void ARateChangeAtAnExtension_AppliesFromTheDayAfterTheOldEnd()
    {
        // Two weeks at 50/70, extended by two weeks at 55/80. Old end = day 13, so the new rates apply from day 14.
        var change = new SpreadRateChange(Monday.AddDays(14), 50m, 70m, 55m, 80m);
        var assignment = Assignment(0, 27, 55m, 80m, Hourly, 36m, change);

        Assert.Equal(720m, SpreadRules.SpreadIn(assignment, Monday, Monday.AddDays(6)).Spread);
        Assert.Equal(720m, SpreadRules.SpreadIn(assignment, Monday.AddDays(7), Monday.AddDays(13)).Spread);
        Assert.Equal(900m, SpreadRules.SpreadIn(assignment, Monday.AddDays(14), Monday.AddDays(20)).Spread);
        Assert.Equal(900m, SpreadRules.SpreadIn(assignment, Monday.AddDays(21), Monday.AddDays(27)).Spread);
        Assert.Equal(3240m, SpreadRules.SpreadIn(assignment, Monday, Monday.AddDays(27)).Spread);
    }

    [Fact]
    public void AWeekThatStraddlesTheChange_UsesEachDaysOwnRates()
    {
        var change = new SpreadRateChange(Monday.AddDays(14), 50m, 70m, 55m, 80m);
        var assignment = Assignment(0, 27, 55m, 80m, Hourly, 36m, change);

        // Thursday of week two (day 10) to Wednesday of week three (day 16): 4 days at 720/7 and 3 days at 900/7.
        var spread = SpreadRules.SpreadIn(assignment, Monday.AddDays(10), Monday.AddDays(16)).Spread;

        Assert.Equal(Math.Round(4 * 720m / 7 + 3 * 900m / 7, 2), spread);
    }

    [Fact]
    public void TwoChanges_AreAppliedInOrder_AndTheCurrentRatesAreTheLatestPeriod()
    {
        var first = new SpreadRateChange(Monday.AddDays(14), 50m, 70m, 52m, 74m);
        var second = new SpreadRateChange(Monday.AddDays(28), 52m, 74m, 54m, 80m);
        var assignment = Assignment(0, 41, 54m, 80m, Hourly, 36m, second, first);   // given out of order on purpose

        Assert.Equal(new DayRates(50m, 70m), SpreadRules.RateOn(assignment, Monday.AddDays(13)));
        Assert.Equal(new DayRates(52m, 74m), SpreadRules.RateOn(assignment, Monday.AddDays(14)));
        Assert.Equal(new DayRates(52m, 74m), SpreadRules.RateOn(assignment, Monday.AddDays(27)));
        Assert.Equal(new DayRates(54m, 80m), SpreadRules.RateOn(assignment, Monday.AddDays(28)));
        Assert.Equal(new DayRates(54m, 80m), SpreadRules.RateOn(assignment, Monday.AddDays(41)));
    }

    [Fact]
    public void EditingTheCurrentRates_ChangesTheLatestPeriodOnly()
    {
        // The change says 55/80 from day 14 but the rates were later edited to 56/82: earlier days keep the recorded "previous" rates.
        var change = new SpreadRateChange(Monday.AddDays(14), 50m, 70m, 55m, 80m);
        var assignment = Assignment(0, 27, 56m, 82m, Hourly, 36m, change);

        Assert.Equal(new DayRates(50m, 70m), SpreadRules.RateOn(assignment, Monday.AddDays(3)));
        Assert.Equal(new DayRates(56m, 82m), SpreadRules.RateOn(assignment, Monday.AddDays(20)));
    }

    // ---- the margin band

    [Theory]
    [InlineData(50, 100, MarginBandConstants.Strong)]    // 50%
    [InlineData(75, 100, MarginBandConstants.Strong)]    // exactly 25%
    [InlineData(76, 100, MarginBandConstants.Healthy)]   // 24%
    [InlineData(85, 100, MarginBandConstants.Healthy)]   // exactly 15%
    [InlineData(86, 100, MarginBandConstants.Thin)]      // 14%
    [InlineData(100, 100, MarginBandConstants.Thin)]     // nothing left
    [InlineData(110, 100, MarginBandConstants.Thin)]     // pay above bill
    public void TheBand_IsTheMarginAsAShareOfTheBillRate(int pay, int bill, MarginBandConstants expected)
        => Assert.Equal(expected, SpreadRules.BandOf((decimal?)pay, (decimal?)bill));

    [Fact]
    public void WithoutABillRate_ThereIsNoBand()
    {
        Assert.Null(SpreadRules.BandOf(50m, null));
        Assert.Null(SpreadRules.BandOf(null, 70m));
        Assert.Null(SpreadRules.BandOf(50m, 0m));
    }

    [Fact]
    public void BandAround_UsesTheRatesInForceOnTheDayClosestToToday()
    {
        var change = new SpreadRateChange(Monday.AddDays(14), 60m, 70m, 60m, 90m);   // thin (14%) before, strong (33%) after
        var assignment = Assignment(0, 27, 60m, 90m, Hourly, 36m, change);

        Assert.Equal(MarginBandConstants.Thin, SpreadRules.BandAround(assignment, Monday.AddDays(3)));
        Assert.Equal(MarginBandConstants.Strong, SpreadRules.BandAround(assignment, Monday.AddDays(20)));
        Assert.Equal(MarginBandConstants.Thin, SpreadRules.BandAround(assignment, Monday.AddDays(-30)));   // not started: its first day
        Assert.Equal(MarginBandConstants.Strong, SpreadRules.BandAround(assignment, Monday.AddDays(90)));  // over: its last day
    }

    // ---- the report

    [Fact]
    public void GroupBy_DefaultsToClient_AndRefusesAnythingElse()
    {
        Assert.Equal("client", SpreadRules.ParseGroupBy(null, out _));
        Assert.Equal("facility", SpreadRules.ParseGroupBy(" Facility ", out _));
        Assert.Equal("recruiter", SpreadRules.ParseGroupBy("RECRUITER", out _));
        Assert.Null(SpreadRules.ParseGroupBy("specialty", out var error));
        Assert.NotNull(error);
    }

    private static SpreadGroup Group(string name) => new(name, name, false);

    [Fact]
    public void AGroupWithFewerThanFiveAssignments_IsReducedToItsN_AndTheWholeReportToo()
    {
        var assignments = Enumerable.Range(0, 3).Select(_ => Assignment(0, 27, 50m, 70m)).ToList();

        var report = SpreadRules.Build(assignments, Monday, Monday.AddDays(6), "client", (_, _) => Group("A"));

        Assert.True(report.IsSuppressed);
        Assert.Equal(3, report.AssignmentCount);
        Assert.Null(report.TotalSpread);
        var row = Assert.Single(report.Rows);
        Assert.True(row.IsSuppressed);
        Assert.Equal(3, row.AssignmentCount);
        Assert.Null(row.Spread);
        Assert.Empty(row.BandCounts);
    }

    [Fact]
    public void SmallGroupsAreWithheld_WhileTheLargeOnesAndTheTotalAreShown()
    {
        var big = Enumerable.Range(0, 5).Select(_ => Assignment(0, 27, 50m, 70m)).ToList();         // 20/hour = 720 a week
        var small = Enumerable.Range(0, 2).Select(_ => Assignment(0, 27, 60m, 100m)).ToList();      // 40/hour = 1440 a week
        var owner = big.Select(x => x.Id).ToHashSet();

        var report = SpreadRules.Build(big.Concat(small), Monday, Monday.AddDays(6), "client", (a, _) => Group(owner.Contains(a.Id) ? "Big" : "Small"));

        Assert.False(report.IsSuppressed);
        Assert.Equal(7, report.AssignmentCount);
        Assert.Equal(5 * 720m + 2 * 1440m, report.TotalSpread);
        Assert.Equal(report.TotalSpread, report.TotalSpreadPerWeek);
        var shown = report.Rows[0];
        Assert.Equal("Big", shown.Name);
        Assert.Equal(3600m, shown.Spread);
        Assert.Equal(3600m, shown.SpreadPerWeek);
        Assert.Equal([0, 0, 5], shown.BandCounts);
        var withheld = report.Rows[1];
        Assert.True(withheld.IsSuppressed);
        Assert.Equal(2, withheld.AssignmentCount);
        Assert.Null(withheld.Spread);
    }

    [Fact]
    public void Bands_CountEachAssignmentOnceAndSplitTheSpreadByBand()
    {
        var strong = Enumerable.Range(0, 2).Select(_ => Assignment(0, 27, 50m, 100m));    // 50%
        var healthy = Enumerable.Range(0, 2).Select(_ => Assignment(0, 27, 80m, 100m));   // 20%
        var thin = Assignment(0, 27, 95m, 100m);                                            // 5%

        var report = SpreadRules.Build(strong.Concat(healthy).Append(thin), Monday, Monday.AddDays(6), "client", (_, _) => Group("A"));

        var row = Assert.Single(report.Rows);
        Assert.Equal([1, 2, 2], row.BandCounts);   // Thin, Healthy, Strong
        Assert.Equal([1, 2, 2], report.BandCounts);
        Assert.Equal(5 * 36m, row.BandSpreadPerWeek[0]);
        Assert.Equal(2 * 20m * 36m, row.BandSpreadPerWeek[1]);
        Assert.Equal(2 * 50m * 36m, row.BandSpreadPerWeek[2]);
        Assert.Equal(row.Spread, row.BandSpreadPerWeek.Sum());
    }

    [Fact]
    public void AssignmentsWithoutUsableRates_AreCountedApart_AndInNoRow()
    {
        var rated = Enumerable.Range(0, 5).Select(_ => Assignment(0, 27, 50m, 70m)).ToList();
        var unrated = Assignment(0, 27, null, null);
        var noHours = Assignment(0, 27, 50m, 70m, Hourly, null);
        var elsewhere = Assignment(100, 120, null, null);   // not running in the range: not "without rates" either

        var report = SpreadRules.Build(rated.Append(unrated).Append(noHours).Append(elsewhere), Monday, Monday.AddDays(6), "client", (_, _) => Group("A"));

        Assert.Equal(5, report.AssignmentCount);
        Assert.Equal(2, report.AssignmentsWithoutRates);
        Assert.Equal(5, Assert.Single(report.Rows).AssignmentCount);
    }

    [Fact]
    public void TheWeeklyRunRate_IsTheSpreadOverTheWeeksInTheRange()
    {
        var assignments = Enumerable.Range(0, 5).Select(_ => Assignment(0, 27, 50m, 70m)).ToList();

        var report = SpreadRules.Build(assignments, Monday, Monday.AddDays(13), "client", (_, _) => Group("A"));

        Assert.Equal(5 * 720m * 2, report.TotalSpread);
        Assert.Equal(5 * 720m, report.TotalSpreadPerWeek);
    }

    [Fact]
    public void ADayCanBeCreditedToADifferentGroupThanTheNext()
    {
        // A recruiter hand-over after the first week: five assignments, week one to Ann, week two to Ben.
        var assignments = Enumerable.Range(0, 5).Select(_ => Assignment(0, 27, 50m, 70m)).ToList();

        var report = SpreadRules.Build(assignments, Monday, Monday.AddDays(13), "recruiter", (_, day) => Group(day < Monday.AddDays(7) ? "Ann" : "Ben"));

        Assert.Equal(["Ann", "Ben"], report.Rows.Select(x => x.Name).OrderBy(x => x));
        Assert.All(report.Rows, row => Assert.Equal(3600m, row.Spread));
        Assert.Equal(5, report.AssignmentCount);
    }

    [Fact]
    public void TheUnassignedRow_IsLast_AndMarginShareIsTheSpreadOverWhatItBills()
    {
        var a = Enumerable.Range(0, 5).Select(_ => Assignment(0, 27, 50m, 70m)).ToList();
        var none = Enumerable.Range(0, 5).Select(_ => Assignment(0, 27, 40m, 100m)).ToList();
        var noneIds = none.Select(x => x.Id).ToHashSet();

        var report = SpreadRules.Build(a.Concat(none), Monday, Monday.AddDays(6), "client", (x, _) => noneIds.Contains(x.Id) ? new SpreadGroup(string.Empty, "No client", true) : Group("A"));

        Assert.True(report.Rows[^1].IsUnassigned);
        Assert.Equal("A", report.Rows[0].Name);
        Assert.Equal(Math.Round(20m / 70m, 3), report.Rows[0].MarginShare);
        Assert.Equal(Math.Round(60m / 100m, 3), report.Rows[1].MarginShare);
    }
}
