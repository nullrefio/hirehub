using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Assignment;

/// <summary>Chunk 54a: the pure rules. Status is derived from the dates on read (stored only for ended early and cancelled), so the edges are the whole story.</summary>
public class AssignmentRulesTests
{
    private static readonly DateOnly Start = new(2026, 10, 6);
    private static readonly DateOnly End = new(2027, 1, 4);

    [Theory]
    [InlineData("2026-10-05", AssignmentStatusConstants.Scheduled)]   // the day before it starts
    [InlineData("2026-10-06", AssignmentStatusConstants.Active)]      // the first day
    [InlineData("2027-01-04", AssignmentStatusConstants.Active)]      // the last day is still worked
    [InlineData("2027-01-05", AssignmentStatusConstants.Completed)]   // the day after
    public void Derive_FollowsTheDates_AtTheEdges(string today, AssignmentStatusConstants expected)
    {
        Assert.Equal(expected, AssignmentRules.Derive(Start, End, null, DateOnly.Parse(today)));
    }

    [Theory]
    [InlineData(AssignmentStatusConstants.EndedEarly, "2026-09-01")]
    [InlineData(AssignmentStatusConstants.EndedEarly, "2026-11-01")]
    [InlineData(AssignmentStatusConstants.Cancelled, "2026-09-01")]
    [InlineData(AssignmentStatusConstants.Cancelled, "2027-06-01")]
    public void Derive_AStoredEndedEarlyOrCancelled_WinsOverTheDates(AssignmentStatusConstants stored, string today)
    {
        Assert.Equal(stored, AssignmentRules.Derive(Start, End, stored, DateOnly.Parse(today)));
    }

    [Fact]
    public void IsClosed_IsTrueOnlyForEndedEarlyAndCancelled()
    {
        Assert.True(AssignmentRules.IsClosed(AssignmentStatusConstants.EndedEarly));
        Assert.True(AssignmentRules.IsClosed(AssignmentStatusConstants.Cancelled));
        Assert.False(AssignmentRules.IsClosed(null));
    }

    [Theory]
    [InlineData("2027-01-04", true)]
    [InlineData("2027-01-05", false)]
    public void IsLive_IsTrueUntilTheDayAfterTheEnd(string today, bool expected)
    {
        Assert.Equal(expected, AssignmentRules.IsLive(End, null, DateOnly.Parse(today)));
    }

    [Fact]
    public void IsLive_IsFalseForAClosedAssignment_EvenBeforeItsEnd()
    {
        Assert.False(AssignmentRules.IsLive(End, AssignmentStatusConstants.EndedEarly, Start));
    }

    [Fact]
    public void EndFromWeeks_ThirteenWeeksFromOctober6_EndsOnJanuary4()
    {
        Assert.Equal(End, AssignmentRules.EndFromWeeks(Start, 13));
        Assert.Equal(91, AssignmentRules.DurationDays(Start, End));
    }

    [Fact]
    public void FromJob_NeedsBothAStartDateAndAPositiveDuration_AndNeverInventsDates()
    {
        var dates = AssignmentRules.FromJob(new DateTime(2026, 10, 6, 15, 30, 0), 13);
        Assert.Equal(Start, dates!.Value.Start);
        Assert.Equal(End, dates.Value.End);
        Assert.Null(AssignmentRules.FromJob(null, 13));
        Assert.Null(AssignmentRules.FromJob(new DateTime(2026, 10, 6), null));
        Assert.Null(AssignmentRules.FromJob(new DateTime(2026, 10, 6), 0));
        Assert.Null(AssignmentRules.FromJob(new DateTime(2026, 10, 6), -2));
    }

    [Fact]
    public void Margin_Hourly_GivesPerHourAndPerAssignmentFromTheGuaranteedHours()
    {
        var (perHour, perAssignment) = AssignmentRules.Margin(50m, 70m, AssignmentRatePeriodConstants.Hourly, 36m, Start, End);

        Assert.Equal(20m, perHour);
        Assert.Equal(9360m, perAssignment);   // 20 x 36 hours x 13 weeks
    }

    [Fact]
    public void Margin_Weekly_GivesPerAssignmentFromTheWeeks_AndPerHourFromTheGuaranteedHours()
    {
        var (perHour, perAssignment) = AssignmentRules.Margin(1800m, 2520m, AssignmentRatePeriodConstants.Weekly, 36m, Start, End);

        Assert.Equal(20m, perHour);
        Assert.Equal(9360m, perAssignment);   // 720 x 13 weeks
    }

    [Fact]
    public void Margin_WithoutGuaranteedHours_LeavesTheFigureThatNeedsThemNull()
    {
        var hourly = AssignmentRules.Margin(50m, 70m, AssignmentRatePeriodConstants.Hourly, null, Start, End);
        Assert.Equal(20m, hourly.PerHour);
        Assert.Null(hourly.PerAssignment);

        var weekly = AssignmentRules.Margin(1800m, 2520m, AssignmentRatePeriodConstants.Weekly, 0m, Start, End);
        Assert.Null(weekly.PerHour);
        Assert.Equal(9360m, weekly.PerAssignment);
    }

    [Fact]
    public void Margin_WithAMissingRateOrPeriod_IsNull_AndANegativeMarginIsKept()
    {
        var noBill = AssignmentRules.Margin(50m, null, AssignmentRatePeriodConstants.Hourly, 36m, Start, End);
        Assert.Null(noBill.PerHour);
        Assert.Null(noBill.PerAssignment);

        var noPeriod = AssignmentRules.Margin(50m, 70m, null, 36m, Start, End);
        Assert.Null(noPeriod.PerHour);
        Assert.Null(noPeriod.PerAssignment);

        Assert.Equal(-5m, AssignmentRules.Margin(70m, 65m, AssignmentRatePeriodConstants.Hourly, null, Start, End).PerHour);
    }

    // ---- Chunk 67a: the billing rule and the fall-off definition

    [Theory]
    [InlineData("2026-10-05", false)] // the day before it starts
    [InlineData("2026-10-06", true)]  // the first day counts
    [InlineData("2027-01-04", true)]  // the last day counts
    [InlineData("2027-01-05", false)] // the day after
    public void CountsOn_BothEndsAreInclusive(string day, bool expected)
    {
        Assert.Equal(expected, AssignmentRules.CountsOn(DateOnly.Parse(day), Start, End, null));
    }

    [Fact]
    public void CountsOn_ACancelledAssignmentNeverCounts_AnEndedEarlyOneStopsAtItsNewEndDate()
    {
        Assert.False(AssignmentRules.CountsOn(new DateOnly(2026, 11, 1), Start, End, AssignmentStatusConstants.Cancelled));

        // EndEarly moves EndDate to the last day worked, so the early end is "through the new EndDate only".
        var lastDayWorked = new DateOnly(2026, 11, 20);
        Assert.True(AssignmentRules.CountsOn(lastDayWorked, Start, lastDayWorked, AssignmentStatusConstants.EndedEarly));
        Assert.False(AssignmentRules.CountsOn(lastDayWorked.AddDays(1), Start, lastDayWorked, AssignmentStatusConstants.EndedEarly));
    }

    [Theory]
    [InlineData(null, false, false)]
    [InlineData(AssignmentStatusConstants.Cancelled, true, true)]
    [InlineData(AssignmentStatusConstants.EndedEarly, true, false)]
    public void FallOff_IsCancelledOrEndedEarly_AndOnlyCancelledFellOffBeforeTheStart(AssignmentStatusConstants? stored, bool fallOff, bool beforeStart)
    {
        Assert.Equal(fallOff, AssignmentRules.IsFallOff(stored));
        Assert.Equal(beforeStart, AssignmentRules.FellOffBeforeStart(stored));
    }

    [Fact]
    public void Margin_RoundsToTwoPlaces()
    {
        Assert.Equal(0.33m, AssignmentRules.Margin(1m, 1.333m, AssignmentRatePeriodConstants.Hourly, null, Start, End).PerHour);
    }
}
