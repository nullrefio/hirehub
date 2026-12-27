using Nullref.HireHub.Services.Core.Features.Desk.Models;
using Nullref.HireHub.Services.Core.Features.Desk.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Desk;

/// <summary>Chunk 55a: the pure rules of My Desk: the milestone mapping, the Monday-to-Sunday weeks (UTC and a time zone), where a moment falls, the vs-last-week comparison and its arrow.</summary>
public class DeskRulesTests
{
    // Wednesday 2026-09-30 12:00 UTC.
    private static readonly DateTime Now = new(2026, 9, 30, 12, 0, 0, DateTimeKind.Utc);
    private static DateTime Utc(int month, int day, int hour = 0, int minute = 0) => new(2026, month, day, hour, minute, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("2026-09-30", "2026-09-28")]   // Wednesday
    [InlineData("2026-09-28", "2026-09-28")]   // Monday
    [InlineData("2026-10-04", "2026-09-28")]   // Sunday belongs to the week that started on the Monday before
    [InlineData("2026-10-05", "2026-10-05")]
    public void WeeksStartOnMonday(string day, string monday)
        => Assert.Equal(DateOnly.Parse(monday), DeskRules.MondayOf(DateOnly.Parse(day)));

    [Fact]
    public void ThereAreTwelveWeeks_OldestFirst_TheCurrentOneLast_AndTheyAreContiguous()
    {
        var weeks = DeskRules.BuildWeeks(Now, TimeZoneInfo.Utc);

        Assert.Equal(DeskRules.WeekCount, weeks.Count);
        Assert.Equal(new DateOnly(2026, 7, 13), weeks[0].StartsOn);
        Assert.Equal(new DateOnly(2026, 9, 28), weeks[^1].StartsOn);
        Assert.Equal(Utc(9, 28), weeks[^1].StartUtc);
        Assert.Equal(Utc(10, 5), weeks[^1].EndUtc);
        for (var i = 1; i < weeks.Count; i++)
            Assert.Equal(weeks[i - 1].EndUtc, weeks[i].StartUtc);
    }

    [Fact]
    public void AMomentOnTheWeekEdge_BelongsToTheNewWeek_AndTheLastInstantToTheOldOne()
    {
        var weeks = DeskRules.BuildWeeks(Now, TimeZoneInfo.Utc);

        Assert.Equal(11, DeskRules.WeekIndex(Utc(9, 28), weeks));
        Assert.Equal(10, DeskRules.WeekIndex(Utc(9, 28).AddTicks(-1), weeks));
        Assert.Equal(0, DeskRules.WeekIndex(Utc(7, 13), weeks));
        Assert.Equal(-1, DeskRules.WeekIndex(Utc(7, 13).AddTicks(-1), weeks));
        Assert.Equal(-1, DeskRules.WeekIndex(Utc(10, 5), weeks));
    }

    [Fact]
    public void ATimeZone_MovesTheEdges_ToLocalMidnight()
    {
        var chicago = DeskRules.ResolveZone("America/Chicago");   // UTC-5 in September
        var weeks = DeskRules.BuildWeeks(Now, chicago);

        Assert.Equal(new DateOnly(2026, 9, 28), weeks[^1].StartsOn);
        Assert.Equal(Utc(9, 28, 5), weeks[^1].StartUtc);
        // Sunday 22:00 in Chicago is still last week; Monday 00:30 there is the new one.
        Assert.Equal(10, DeskRules.WeekIndex(Utc(9, 28, 3), weeks));
        Assert.Equal(11, DeskRules.WeekIndex(Utc(9, 28, 5, 30), weeks));
        Assert.Equal(new DateOnly(2026, 9, 30), DeskRules.LocalToday(Now, chicago));
    }

    [Fact]
    public void ThePageCanBeOpenedJustAfterMidnightUtc_WhileItIsStillYesterdayInChicago()
    {
        var justAfterMidnightUtcMonday = Utc(9, 28, 0, 30);

        Assert.Equal(new DateOnly(2026, 9, 28), DeskRules.MondayOf(DeskRules.LocalToday(justAfterMidnightUtcMonday, TimeZoneInfo.Utc)));
        Assert.Equal(new DateOnly(2026, 9, 21), DeskRules.MondayOf(DeskRules.LocalToday(justAfterMidnightUtcMonday, DeskRules.ResolveZone("America/Chicago"))));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Not/AZone")]
    public void AnUnknownOrMissingTimeZone_IsUtc(string? zone)
        => Assert.Equal(TimeZoneInfo.Utc, DeskRules.ResolveZone(zone));

    [Fact]
    public void TheMilestoneMapping_IsThePublishedOne()
    {
        Assert.Equal(
            [StageMilestoneConstants.Assessment, StageMilestoneConstants.Interview, StageMilestoneConstants.Onsite, StageMilestoneConstants.Offer, StageMilestoneConstants.Hired],
            DeskRules.Milestones(DeskMetricConstants.Submittals));
        Assert.Equal([StageMilestoneConstants.Interview, StageMilestoneConstants.Onsite], DeskRules.Milestones(DeskMetricConstants.Interviews));
        Assert.Equal([StageMilestoneConstants.Offer], DeskRules.Milestones(DeskMetricConstants.Offers));
        Assert.Equal([StageMilestoneConstants.Hired], DeskRules.Milestones(DeskMetricConstants.Starts));
        Assert.DoesNotContain(StageMilestoneConstants.Archived, DeskRules.Milestones(DeskMetricConstants.Submittals));
        Assert.DoesNotContain(StageMilestoneConstants.Screen, DeskRules.Milestones(DeskMetricConstants.Submittals));
    }

    [Fact]
    public void AMetric_CountsEachWeek_AndComparesWithLastWeekUpToTheSamePoint()
    {
        var weeks = DeskRules.BuildWeeks(Now, TimeZoneInfo.Utc);
        var entries = new List<DateTime>
        {
            Utc(9, 28, 9), Utc(9, 29, 10),                   // this week: 2
            Utc(9, 21, 8), Utc(9, 24, 8), Utc(9, 25, 8),     // last week: 3, of which one by Wednesday noon
            Utc(7, 14),                                      // the oldest week
            Utc(7, 1),                                       // before the window: not drawn
        };

        var metric = DeskRules.BuildMetric(DeskMetricConstants.Interviews, entries, weeks, Now);

        Assert.Equal(DeskMetricConstants.Interviews, metric.Metric);
        Assert.Equal(2, metric.ThisWeek);
        Assert.Equal(3, metric.LastWeek);
        Assert.Equal(1, metric.LastWeekToDate);
        Assert.Equal(DeskTrendConstants.Up, metric.Trend);
        Assert.Equal(12, metric.Weeks.Count);
        Assert.Equal(1, metric.Weeks[0].Count);
        Assert.Equal(3, metric.Weeks[10].Count);
        Assert.Equal(2, metric.Weeks[11].Count);
        Assert.True(metric.Weeks[11].IsCurrentWeek);
        Assert.All(metric.Weeks.Take(11), w => Assert.False(w.IsCurrentWeek));
        Assert.Equal(new DateOnly(2026, 9, 28), metric.Weeks[11].StartsOn);
        Assert.Equal(6, metric.Weeks.Sum(w => w.Count));
    }

    [Theory]
    [InlineData(2, 1, DeskTrendConstants.Up)]
    [InlineData(1, 1, DeskTrendConstants.Level)]
    [InlineData(0, 0, DeskTrendConstants.Level)]
    [InlineData(0, 1, DeskTrendConstants.Down)]
    public void TheArrow_IsUpDownOrLevel(int thisWeek, int lastToDate, DeskTrendConstants expected)
        => Assert.Equal(expected, DeskRules.TrendOf(thisWeek, lastToDate));

    [Fact]
    public void NothingAtAll_IsFourZeroSeries_NotAnError()
    {
        var weeks = DeskRules.BuildWeeks(Now, TimeZoneInfo.Utc);

        var metric = DeskRules.BuildMetric(DeskMetricConstants.Starts, [], weeks, Now);

        Assert.Equal(0, metric.ThisWeek);
        Assert.Equal(DeskTrendConstants.Level, metric.Trend);
        Assert.Equal(12, metric.Weeks.Count);
        Assert.All(metric.Weeks, w => Assert.Equal(0, w.Count));
    }
}
