using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 55d: the pure rules of the openings-flow chart, without a database. Weeks run Monday to Sunday (UTC). <see cref="Monday"/> is 2026-03-02, a Monday; every instant is written relative to it.
/// </summary>
public class OpeningsFlowRulesTests
{
    private static readonly DateOnly Monday = new(2026, 3, 2);
    private static readonly DateTime Now = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    private static DateTime At(int day, int hour = 12) => Monday.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(day).AddHours(hour);

    private static FlowOpening Open(int openedDay) => new(At(openedDay), null, false);
    private static FlowOpening Filled(int openedDay, int closedDay) => new(At(openedDay), At(closedDay), true);
    private static FlowOpening Cancelled(int openedDay, int closedDay) => new(At(openedDay), At(closedDay), false);

    [Fact]
    public void MondayOf_MovesAnyDayBackToItsMonday()
    {
        Assert.Equal(Monday, OpeningsFlowRules.MondayOf(Monday));
        Assert.Equal(Monday, OpeningsFlowRules.MondayOf(Monday.AddDays(3)));
        Assert.Equal(Monday, OpeningsFlowRules.MondayOf(Monday.AddDays(6))); // Sunday
        Assert.Equal(Monday.AddDays(7), OpeningsFlowRules.MondayOf(Monday.AddDays(7)));
    }

    [Fact]
    public void Build_CountsOpenedFilledAndTheBacklogPerWeek()
    {
        var report = OpeningsFlowRules.Build(
        [
            Open(1),                // week 0: opened, still open
            Filled(2, 9),           // opened week 0, filled week 1
            Cancelled(8, 15),       // opened week 1, closed unfilled week 2
            Open(16),               // week 2
        ], Monday, Monday.AddDays(20), Now);

        Assert.Equal(Monday, report.From);
        Assert.Equal(ReportTypeConstants.Activity, report.ReportType);
        Assert.Equal(3, report.Weeks.Count);
        Assert.Equal(new[] { 2, 1, 1 }, report.Weeks.Select(x => x.OpenedCount));
        Assert.Equal(new[] { 0, 1, 0 }, report.Weeks.Select(x => x.FilledCount));
        Assert.Equal(new[] { 0, 0, 1 }, report.Weeks.Select(x => x.ClosedUnfilledCount));
        Assert.Equal(new[] { 2, 2, 2 }, report.Weeks.Select(x => x.OpenBacklog)); 
        Assert.Equal(new[] { Monday, Monday.AddDays(7), Monday.AddDays(14) }, report.Weeks.Select(x => x.WeekStart));
        Assert.Equal(4, report.TotalOpened);
        Assert.Equal(1, report.TotalFilled);
        Assert.Equal(1, report.TotalClosedUnfilled);
        Assert.Equal(0, report.StartingBacklog);
        Assert.Equal(0, report.ReopenedCount);
    }

    [Fact]
    public void Build_MeanOpenAge_IsTheAverageAgeAtTheEndOfEachWeekOfTheOpeningsStillOpenThen()
    {
        var report = OpeningsFlowRules.Build(
        [
            Open(1),                // open at the end of weeks 0, 1 and 2: 5.5, 12.5 and 19.5 days old
            Filled(2, 9),           // open at the end of week 0 only: 4.5 days old
            Cancelled(8, 15),       // open at the end of week 1 only: 5.5 days old
            Open(16),               // open at the end of week 2: 4.5 days old
        ], Monday, Monday.AddDays(20), Now);

        Assert.Equal(new double?[] { 5.0, 9.0, 12.0 }, report.Weeks.Select(x => x.MeanOpenAgeDays));
    }

    [Fact]
    public void Build_MeanOpenAge_OfTheWeekStillRunning_IsMeasuredToNow()
    {
        var report = OpeningsFlowRules.Build([Open(1), Open(16)], Monday, Monday.AddDays(20), At(17));

        // Week 2 has not ended: Open(1) is 16 days old now and Open(16) is 1 day old.
        Assert.True(report.Weeks[2].IsPartial);
        Assert.Equal(8.5, report.Weeks[2].MeanOpenAgeDays);
    }

    [Fact]
    public void Build_MeanOpenAge_IsNullForAWeekWithNothingOpen_AndCountsOpeningsOpenedBeforeTheRange()
    {
        var empty = OpeningsFlowRules.Build([Filled(1, 2), new FlowOpening(null, null, false)], Monday, Monday.AddDays(13), Now);
        Assert.Equal(new double?[] { null, null }, empty.Weeks.Select(x => x.MeanOpenAgeDays));

        var before = OpeningsFlowRules.Build([Open(-30)], Monday, Monday.AddDays(6), Now);
        Assert.Equal(36.5, before.Weeks.Single().MeanOpenAgeDays); // opened at noon 30 days before the Monday; the week ends 7 days after it: 37 days minus 12 hours
        Assert.Equal(1, before.StartingBacklog);
    }

    [Fact]
    public void Build_MeanOpenAge_OfAReopenedOpening_RunsFromItsLatestOpen()
    {
        // Closed on day 3, opened again on day 10: open (and 3.5 days old) at the end of week 1; the stale close is ignored.
        var report = OpeningsFlowRules.Build([new FlowOpening(At(10), At(3), false)], Monday, Monday.AddDays(13), Now);

        Assert.Equal(new double?[] { null, 3.5 }, report.Weeks.Select(x => x.MeanOpenAgeDays));
        Assert.Equal(1, report.ReopenedCount);
    }

    [Fact]
    public void Build_TheBacklogGrowsWhenOpeningsOutrunFills()
    {
        // Three openings a week, one fill a week, for four weeks.
        var openings = new List<FlowOpening>();
        for (var week = 0; week < 4; week++)
        {
            openings.Add(Open(week * 7));
            openings.Add(Open(week * 7 + 1));
            openings.Add(Filled(week * 7 + 2, week * 7 + 4));
        }

        var report = OpeningsFlowRules.Build(openings, Monday, Monday.AddDays(27), Now);

        Assert.Equal(new[] { 3, 3, 3, 3 }, report.Weeks.Select(x => x.OpenedCount));
        Assert.Equal(new[] { 1, 1, 1, 1 }, report.Weeks.Select(x => x.FilledCount));
        Assert.Equal(new[] { 2, 4, 6, 8 }, report.Weeks.Select(x => x.OpenBacklog));
    }

    [Fact]
    public void Build_OpeningsAlreadyOpenAtTheStartAreTheStartingBacklog_AndCloseInsideTheRange()
    {
        var report = OpeningsFlowRules.Build(
        [
            Open(-30),                 // still open: starting backlog
            Filled(-20, 3),            // open at the start, filled in week 0
            Filled(-20, -10),          // closed before the range: ignored altogether
            Cancelled(-40, -35),       // ignored
        ], Monday, Monday.AddDays(13), Now);

        Assert.Equal(2, report.StartingBacklog);
        Assert.Equal(new[] { 0, 0 }, report.Weeks.Select(x => x.OpenedCount));
        Assert.Equal(new[] { 1, 0 }, report.Weeks.Select(x => x.FilledCount));
        Assert.Equal(new[] { 1, 1 }, report.Weeks.Select(x => x.OpenBacklog));
        Assert.Equal(0, report.TotalOpened);
    }

    [Fact]
    public void Build_ARangeStartingMidWeekIsWidenedBackToItsMonday_AndTheLastWeekIsTheOneHoldingTheEndDay()
    {
        var report = OpeningsFlowRules.Build([Open(0), Open(6), Open(7), Open(21)], Monday.AddDays(4), Monday.AddDays(9), Now);

        Assert.Equal(Monday, report.From);
        Assert.Equal(Monday.AddDays(9), report.To);
        Assert.Equal(2, report.Weeks.Count);
        Assert.Equal(new[] { 2, 1 }, report.Weeks.Select(x => x.OpenedCount)); // the Monday and Sunday of week 0, then week 1; day 21 is outside
    }

    [Fact]
    public void Build_WeekEdges_SundayNightBelongsToTheOldWeek_MondayMorningToTheNext()
    {
        var sundayLate = new FlowOpening(At(6, 23).AddMinutes(59), null, false);
        var mondayEarly = new FlowOpening(At(7, 0), null, false);

        var report = OpeningsFlowRules.Build([sundayLate, mondayEarly], Monday, Monday.AddDays(7), Now);

        Assert.Equal(new[] { 1, 1 }, report.Weeks.Select(x => x.OpenedCount));
    }

    [Fact]
    public void Build_AReopenedOpeningIsOpenedOnceAtItsLatestOpen_AndItsStaleCloseIsNotCounted()
    {
        // Opened day 1, filled (closed) day 3, opened again day 10: OpenedAt is now day 10, ClosedAt day 3 is stale.
        var reopened = new FlowOpening(At(10), At(3), true);

        Assert.True(OpeningsFlowRules.IsReopened(reopened));
        Assert.True(OpeningsFlowRules.IsOpen(reopened));
        Assert.Null(OpeningsFlowRules.EffectiveClose(reopened));

        var report = OpeningsFlowRules.Build([reopened], Monday, Monday.AddDays(20), Now);

        Assert.Equal(new[] { 0, 1, 0 }, report.Weeks.Select(x => x.OpenedCount));
        Assert.Equal(new[] { 0, 0, 0 }, report.Weeks.Select(x => x.FilledCount));
        Assert.Equal(new[] { 0, 0, 0 }, report.Weeks.Select(x => x.ClosedUnfilledCount));
        Assert.Equal(new[] { 0, 1, 1 }, report.Weeks.Select(x => x.OpenBacklog));
        Assert.Equal(1, report.ReopenedCount);
    }

    [Fact]
    public void Build_AReopenedOpeningThatOpenedBeforeTheRange_CountsInTheStartingBacklog()
    {
        var report = OpeningsFlowRules.Build([new FlowOpening(At(-5), At(-20), true)], Monday, Monday.AddDays(6), Now);

        Assert.Equal(1, report.StartingBacklog);
        Assert.Equal(1, report.Weeks[0].OpenBacklog);
        Assert.Equal(0, report.ReopenedCount); // its latest open is outside the range
    }

    [Fact]
    public void Build_AnOpeningOpenedAndClosedAtTheSameInstant_IsClosed()
    {
        var instant = new FlowOpening(At(2), At(2), false);

        Assert.False(OpeningsFlowRules.IsReopened(instant));
        Assert.False(OpeningsFlowRules.IsOpen(instant));

        var report = OpeningsFlowRules.Build([instant], Monday, Monday.AddDays(6), Now);
        Assert.Equal(1, report.Weeks[0].OpenedCount);
        Assert.Equal(1, report.Weeks[0].ClosedUnfilledCount);
        Assert.Equal(0, report.Weeks[0].OpenBacklog);
    }

    [Fact]
    public void Build_AnOpeningThatWasNeverApproved_IsIgnored()
    {
        var report = OpeningsFlowRules.Build([new FlowOpening(null, null, false), new FlowOpening(null, At(1), false)], Monday, Monday.AddDays(6), Now);

        Assert.Equal(0, report.TotalOpened);
        Assert.Equal(0, report.TotalClosedUnfilled);
        Assert.Equal(0, report.Weeks[0].OpenBacklog);
        Assert.False(OpeningsFlowRules.IsOpen(new FlowOpening(null, null, false)));
    }

    [Fact]
    public void Build_TheWeekStillRunningIsPartial()
    {
        var thursday = new DateTime(2026, 3, 5, 9, 0, 0, DateTimeKind.Utc);

        var report = OpeningsFlowRules.Build([], Monday, Monday.AddDays(6), thursday);

        Assert.True(Assert.Single(report.Weeks).IsPartial);
    }

    [Fact]
    public void Build_AFinishedWeekIsNotPartial()
    {
        var report = OpeningsFlowRules.Build([], Monday, Monday.AddDays(13), new DateTime(2026, 3, 9, 0, 0, 0, DateTimeKind.Utc));

        Assert.False(report.Weeks[0].IsPartial);
        Assert.True(report.Weeks[1].IsPartial);
    }

    [Fact]
    public void Build_NoOpenings_GivesZeroedWeeks()
    {
        var report = OpeningsFlowRules.Build([], Monday, Monday.AddDays(6), Now);

        var week = Assert.Single(report.Weeks);
        Assert.Equal(0, week.OpenedCount);
        Assert.Equal(0, week.OpenBacklog);
    }
}
