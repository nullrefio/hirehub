using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 64a: the pure rules of the booked-GP report, without a database. <see cref="Monday"/> is 2026-03-02; <see cref="Today"/> is the Wednesday of that week, so week one is the current week in full. A running 50/70 hourly assignment at 36 hours
/// earns 720 a week.
/// </summary>
public class BookedGpRulesTests
{
    private static readonly DateOnly Monday = new(2026, 3, 2);
    private static readonly DateOnly Today = Monday.AddDays(2);

    private static SpreadAssignment Assignment(int startDay, int endDay, decimal? pay = 50m, decimal? bill = 70m, AssignmentRatePeriodConstants? period = AssignmentRatePeriodConstants.Hourly, decimal? hours = 36m, params SpreadRateChange[] changes)
        => new(Guid.NewGuid(), Monday.AddDays(startDay), Monday.AddDays(endDay), pay, bill, period, hours, changes);

    private static BookedGpSource Source(SpreadAssignment assignment, bool upside = false) => new(assignment, upside);

    private static List<BookedGpSource> Five(int startDay = 0, int endDay = 6 * 7 - 1) => Enumerable.Range(0, 5).Select(_ => Source(Assignment(startDay, endDay))).ToList();

    // ---- the horizon

    [Fact]
    public void TheHorizon_FromAWednesday_StartsThatMonday_AndRunsMondayToSunday()
    {
        var horizon = BookedGpRules.Horizon(Today, 3);

        Assert.Equal(3, horizon.Count);
        Assert.Equal((Monday, Monday.AddDays(6)), horizon[0]);
        Assert.Equal((Monday.AddDays(14), Monday.AddDays(20)), horizon[2]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(27)]
    [InlineData(-1)]
    public void WeeksOutsideOneToTwentySix_Are422(int weeks)
        => Assert.Throws<RequestValidationException>(() => BookedGpRules.ValidateWeeks(weeks));

    [Theory]
    [InlineData(1)]
    [InlineData(13)]
    [InlineData(26)]
    public void WeeksOneToTwentySix_AreAccepted(int weeks) => Assert.Equal(weeks, BookedGpRules.ValidateWeeks(weeks));

    // ---- contracted

    [Fact]
    public void AFullWeek_IsTheWeeklyMargin_AndAPartWeekIsProRatedByDays()
    {
        var sources = Five();
        sources.Add(Source(Assignment(3, 6 * 7 - 1)));   // starts Thursday: 4 of 7 days in week one

        var report = BookedGpRules.Build(sources, Today, 2, null, 0, 0, false);

        Assert.Equal(5 * 720m + 411.43m, report.Weeks[0].Contracted);
        Assert.Equal(6 * 720m, report.Weeks[1].Contracted);
        Assert.Equal(6, report.Weeks[0].ContractedCount);
        Assert.Equal(6, report.AssignmentCount);
        Assert.Equal(report.Weeks[0].Contracted + report.Weeks[1].Contracted, report.TotalContracted);
    }

    [Fact]
    public void AnHourlyRate_IsMultipliedByTheHours_AWeeklyRateIsNot()
    {
        var sources = Five();
        sources.Add(Source(Assignment(0, 27, 2000m, 2500m, AssignmentRatePeriodConstants.Weekly, null)));

        var report = BookedGpRules.Build(sources, Today, 1, null, 0, 0, false);

        Assert.Equal(5 * 720m + 500m, report.Weeks[0].Contracted);
    }

    [Fact]
    public void ARateChangeMidHorizon_AppliesFromTheDayAfterTheOldEnd()
    {
        // Ended Sunday of week one at 50/70, now extended at 50/90 (1080 a week).
        var change = new SpreadRateChange(Monday.AddDays(7), 50m, 70m, 50m, 90m);
        var sources = Five();
        sources.Add(Source(Assignment(0, 13, 50m, 90m, AssignmentRatePeriodConstants.Hourly, 36m, change)));

        var report = BookedGpRules.Build(sources, Today, 2, null, 0, 0, false);

        Assert.Equal(5 * 720m + 720m, report.Weeks[0].Contracted);
        Assert.Equal(5 * 720m + 1440m, report.Weeks[1].Contracted);
    }

    [Fact]
    public void AssignmentsWithoutUsableRates_AreCounted_NeverGuessed()
    {
        var sources = Five();
        sources.Add(Source(Assignment(0, 27, null, null)));
        sources.Add(Source(Assignment(0, 27, 50m, 70m, AssignmentRatePeriodConstants.Hourly, null)));

        var report = BookedGpRules.Build(sources, Today, 2, null, 0, 0, false);

        Assert.Equal(5, report.AssignmentCount);
        Assert.Equal(2, report.AssignmentsWithoutRates);
        Assert.Equal(5 * 720m, report.Weeks[0].Contracted);
    }

    // ---- the upside band

    [Fact]
    public void TheUpsideBand_IsLiveEndingInsideTheHorizon_UnlessTheNewestOutcomeSaysNo()
    {
        var horizonEnd = Monday.AddDays(13 * 7 - 1);
        var end = Monday.AddDays(20);

        Assert.True(BookedGpRules.InUpsideBand(end, null, null, Today, horizonEnd));
        Assert.True(BookedGpRules.InUpsideBand(end, null, RedeployOutcomeConstants.Extending, Today, horizonEnd));
        Assert.False(BookedGpRules.InUpsideBand(end, null, RedeployOutcomeConstants.NotInterested, Today, horizonEnd));
        Assert.False(BookedGpRules.InUpsideBand(end, null, RedeployOutcomeConstants.PlacedElsewhere, Today, horizonEnd));
        Assert.False(BookedGpRules.InUpsideBand(end, AssignmentStatusConstants.Cancelled, null, Today, horizonEnd));
        Assert.False(BookedGpRules.InUpsideBand(end, AssignmentStatusConstants.EndedEarly, null, Today, horizonEnd));
        Assert.False(BookedGpRules.InUpsideBand(horizonEnd.AddDays(1), null, null, Today, horizonEnd));
        Assert.False(BookedGpRules.InUpsideBand(Today.AddDays(-1), null, null, Today, horizonEnd));
        Assert.True(BookedGpRules.InUpsideBand(Today, null, null, Today, horizonEnd));
    }

    [Fact]
    public void TheUpside_IsFourWeeksAtTheRatesOfTheLastDay_ClippedAtTheHorizon()
    {
        var change = new SpreadRateChange(Monday.AddDays(7), 50m, 70m, 50m, 90m);
        var ending = Assignment(0, 9, 50m, 90m, AssignmentRatePeriodConstants.Hourly, 36m, change);   // ends Wednesday of week two

        var upside = BookedGpRules.UpsideOf(ending);

        Assert.Equal(ending.End.AddDays(1), upside.Start);
        Assert.Equal(ending.End.AddDays(28), upside.End);
        Assert.Empty(upside.Changes);

        var sources = Five();
        sources.Add(Source(ending, upside: true));
        var report = BookedGpRules.Build(sources, Today, 3, null, 0, 0, false);

        // 1440 a week at 50/90: 4 days of week two, a full week three (the horizon ends there, the other 3 weeks fall outside).
        Assert.Equal(1, report.EndingCount);
        Assert.Equal(Math.Round(4 * 1440m / 7m, 2), report.Weeks[1].Upside);
        Assert.Equal(1440m, report.Weeks[2].Upside);
        Assert.Equal(0m, report.Weeks[0].Upside);
        Assert.Equal(0, report.Weeks[0].EndingCount);
        Assert.Equal(1, report.Weeks[2].EndingCount);
        Assert.Equal(report.Weeks[1].Upside + 1440m, report.TotalUpside);
    }

    [Fact]
    public void AnAssignmentNotInTheBand_AddsNoUpside()
    {
        var sources = Five();
        sources.Add(Source(Assignment(0, 9)));

        var report = BookedGpRules.Build(sources, Today, 3, null, 0, 0, false);

        Assert.Equal(0, report.EndingCount);
        Assert.Equal(0m, report.TotalUpside);
    }

    // ---- the extension rate and the expected line

    [Theory]
    [InlineData(4, 4)]
    [InlineData(0, 0)]
    public void TheExtensionRate_IsNullUnderFiveEnded(int ended, int extended) => Assert.Null(BookedGpRules.ExtensionRate(ended, extended));

    [Fact]
    public void TheExtensionRate_IsTheExtendedShare()
    {
        Assert.Equal(2m / 6m, BookedGpRules.ExtensionRate(6, 2)!.Value, 3);
        Assert.Equal(1m, BookedGpRules.ExtensionRate(5, 5));
    }

    [Fact]
    public void WithoutAnExtensionRate_ThereIsNoExpectedLine()
    {
        var sources = Five();
        sources.Add(Source(Assignment(0, 9), upside: true));

        var report = BookedGpRules.Build(sources, Today, 3, null, 4, 4, false);

        Assert.Null(report.ExtensionRate);
        Assert.Null(report.TotalExpected);
        Assert.All(report.Weeks, x => Assert.Null(x.Expected));
        Assert.NotNull(report.TotalUpside);
    }

    [Fact]
    public void Expected_IsContractedPlusUpsideTimesTheRate_RoundedToCents()
    {
        var rate = BookedGpRules.ExtensionRate(6, 2);
        var sources = Five();
        sources.Add(Source(Assignment(0, 9), upside: true));

        var report = BookedGpRules.Build(sources, Today, 3, rate, 6, 2, false);

        Assert.Equal(2, report.ExtendedCount);
        Assert.Equal(6, report.EndedCount);
        foreach (var week in report.Weeks)
            Assert.Equal(Math.Round(week.Contracted!.Value + week.Upside!.Value * rate!.Value, 2, MidpointRounding.AwayFromZero), week.Expected);
        Assert.Equal(report.Weeks.Sum(x => x.Expected), report.TotalExpected);
    }

    // ---- small N and hidden rates

    [Fact]
    public void UnderFiveRatedAssignments_TheReportIsReducedToItsN()
    {
        var sources = Five().Take(4).ToList();

        var report = BookedGpRules.Build(sources, Today, 2, 0.5m, 10, 5, false);

        Assert.True(report.IsSuppressed);
        Assert.Equal(4, report.AssignmentCount);
        Assert.Null(report.TotalContracted);
        Assert.Null(report.TotalUpside);
        Assert.Null(report.TotalExpected);
        Assert.All(report.Weeks, x =>
        {
            Assert.Null(x.Contracted);
            Assert.Null(x.Upside);
            Assert.Null(x.Expected);
            Assert.Equal(4, x.ContractedCount);
        });
    }

    [Fact]
    public void WithRatesHidden_EveryMoneyFieldIsNull_AndTheCountsStay()
    {
        var sources = Five();
        sources.Add(Source(Assignment(0, 9), upside: true));

        var report = BookedGpRules.Build(sources, Today, 3, 0.5m, 10, 5, ratesHidden: true);

        Assert.True(report.RatesHidden);
        Assert.False(report.IsSuppressed);
        Assert.Equal(6, report.AssignmentCount);
        Assert.Equal(1, report.EndingCount);
        Assert.Null(report.TotalContracted);
        Assert.Null(report.TotalUpside);
        Assert.Null(report.TotalExpected);
        Assert.All(report.Weeks, x =>
        {
            Assert.Null(x.Contracted);
            Assert.Null(x.Expected);
        });
        Assert.Equal(6, report.Weeks[0].ContractedCount);
    }

    [Fact]
    public void WhenSmallNIsNotApplied_TheCallersOwnFiguresAreShownWhateverTheN()
    {
        var report = BookedGpRules.Build([Source(Assignment(0, 27))], Today, 1, null, 0, 0, false, applySmallN: false);

        Assert.False(report.IsSuppressed);
        Assert.Equal(720m, report.TotalContracted);
    }

    [Fact]
    public void AnEmptyBook_IsSuppressedWithZeroCounts()
    {
        var report = BookedGpRules.Build([], Today, 13, null, 0, 0, false);

        Assert.True(report.IsSuppressed);
        Assert.Equal(13, report.Weeks.Count);
        Assert.Equal(0, report.AssignmentCount);
        Assert.Equal(ReportTypeConstants.Snapshot, report.ReportType);
    }
}
