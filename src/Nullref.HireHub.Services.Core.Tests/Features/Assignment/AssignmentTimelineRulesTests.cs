using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Assignment;

/// <summary>Chunk 54b: the pure window, marker and extension-tail rules of the assignment timeline.</summary>
public class AssignmentTimelineRulesTests
{
    private static readonly DateOnly Today = new(2026, 10, 3);

    [Fact]
    public void ResolveWindow_WithNothingGiven_RunsFromOneMonthBeforeTodayForNineMonths()
    {
        var (from, to) = AssignmentTimelineRules.ResolveWindow(null, null, Today);

        Assert.Equal(new DateOnly(2026, 9, 3), from);
        Assert.Equal(new DateOnly(2027, 6, 3), to);
    }

    [Fact]
    public void ResolveWindow_WithOnlyFrom_DerivesTheEnd_AndWithOnlyTo_DerivesTheStart()
    {
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 10, 1)), AssignmentTimelineRules.ResolveWindow(new DateOnly(2026, 1, 1), null, Today));
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 10, 1)), AssignmentTimelineRules.ResolveWindow(null, new DateOnly(2026, 10, 1), Today));
    }

    [Fact]
    public void ResolveWindow_AcceptsExactlyEighteenMonths_AndRefusesOneDayMore()
    {
        var from = new DateOnly(2026, 1, 15);

        Assert.Equal(from.AddMonths(18), AssignmentTimelineRules.ResolveWindow(from, from.AddMonths(18), Today).To);
        var error = Assert.Throws<CodedUnprocessableException>(() => AssignmentTimelineRules.ResolveWindow(from, from.AddMonths(18).AddDays(1), Today));
        Assert.Equal("window_too_large", error.Code);
    }

    [Fact]
    public void ResolveWindow_RefusesAReversedWindow_AndAcceptsASingleDay()
    {
        var error = Assert.Throws<CodedUnprocessableException>(() => AssignmentTimelineRules.ResolveWindow(new DateOnly(2026, 10, 2), new DateOnly(2026, 10, 1), Today));
        Assert.Equal("invalid_window", error.Code);
        Assert.Equal((Today, Today), AssignmentTimelineRules.ResolveWindow(Today, Today, Today));
    }

    [Theory]
    [InlineData(10, 20, 20, 30, true)]   // starts on the last day of the window
    [InlineData(10, 20, 1, 10, true)]    // ends on the first day of the window
    [InlineData(10, 20, 21, 30, false)]
    [InlineData(10, 20, 1, 9, false)]
    public void Overlaps_CountsBothEdgesAsInside(int start, int end, int windowFrom, int windowTo, bool expected)
    {
        var day = new DateOnly(2026, 10, 1);
        Assert.Equal(expected, AssignmentTimelineRules.Overlaps(day.AddDays(start - 1), day.AddDays(end - 1), day.AddDays(windowFrom - 1), day.AddDays(windowTo - 1)));
    }

    [Fact]
    public void DaysBeforeEnd_IsZeroOnTheLastDay_AndCountsWholeDays()
    {
        var end = new DateOnly(2027, 1, 4);

        Assert.Equal(0, AssignmentTimelineRules.DaysBeforeEnd(end, end));
        Assert.Equal(45, AssignmentTimelineRules.DaysBeforeEnd(new DateOnly(2026, 11, 20), end));
    }

    [Fact]
    public void OriginalEnd_IsTheEarliestPreviousEndDate_OrNullWhenNeverExtended()
    {
        Assert.Null(AssignmentTimelineRules.OriginalEnd([]));
        Assert.Equal(new DateOnly(2027, 1, 4), AssignmentTimelineRules.OriginalEnd([new DateOnly(2027, 2, 1), new DateOnly(2027, 1, 4), new DateOnly(2027, 3, 1)]));
    }

    [Fact]
    public void TailStart_IsTheDayAfterTheOriginalEnd_AndNullWhenThereIsNoTail()
    {
        var original = new DateOnly(2027, 1, 4);

        Assert.Equal(new DateOnly(2027, 1, 5), AssignmentTimelineRules.TailStart(original, new DateOnly(2027, 2, 1)));
        Assert.Null(AssignmentTimelineRules.TailStart(null, new DateOnly(2027, 2, 1)));
        Assert.Null(AssignmentTimelineRules.TailStart(original, original));
        Assert.Null(AssignmentTimelineRules.TailStart(original, new DateOnly(2026, 12, 20)));
    }

    [Theory]
    [InlineData(AssignmentStatusConstants.Scheduled, true)]
    [InlineData(AssignmentStatusConstants.Active, true)]
    [InlineData(AssignmentStatusConstants.Completed, false)]
    [InlineData(AssignmentStatusConstants.EndedEarly, false)]
    [InlineData(AssignmentStatusConstants.Cancelled, false)]
    public void ShowsCredentialMarkers_OnlyForLiveBars(AssignmentStatusConstants status, bool expected)
    {
        Assert.Equal(expected, AssignmentTimelineRules.ShowsCredentialMarkers(status));
    }

    [Fact]
    public void ShowsJobStart_OnlyForAScheduledBarWhoseJobStartsInsideIt()
    {
        var start = new DateOnly(2026, 10, 6);
        var end = new DateOnly(2027, 1, 4);

        Assert.True(AssignmentTimelineRules.ShowsJobStart(AssignmentStatusConstants.Scheduled, start, start, end));
        Assert.False(AssignmentTimelineRules.ShowsJobStart(AssignmentStatusConstants.Active, start, start, end));
        Assert.False(AssignmentTimelineRules.ShowsJobStart(AssignmentStatusConstants.Scheduled, null, start, end));
        Assert.False(AssignmentTimelineRules.ShowsJobStart(AssignmentStatusConstants.Scheduled, start.AddDays(-1), start, end));
    }
}
