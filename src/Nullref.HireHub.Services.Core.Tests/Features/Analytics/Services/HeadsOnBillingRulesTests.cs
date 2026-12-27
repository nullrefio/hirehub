using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 64a: the pure rules of heads on billing, without a database. <see cref="Monday"/> is 2026-03-02; <see cref="Today"/> is the Wednesday of that week.</summary>
public class HeadsOnBillingRulesTests
{
    private static readonly DateOnly Monday = new(2026, 3, 2);
    private static readonly DateOnly Today = Monday.AddDays(2);

    private static (Guid, DateOnly, DateOnly) Row(Guid candidate, int startDay, int endDay) => (candidate, Monday.AddDays(startDay), Monday.AddDays(endDay));

    private static List<(Guid, DateOnly, DateOnly)> Five(int startDay = 0, int endDay = 27) => Enumerable.Range(0, 5).Select(_ => Row(Guid.NewGuid(), startDay, endDay)).ToList();

    [Fact]
    public void TheDefaultRange_Is25WeeksBack_To13WeeksAhead_MondayToSunday()
    {
        var (from, to) = HeadsOnBillingRules.Resolve(null, null, Today);

        Assert.Equal(Monday.AddDays(-25 * 7), from);
        Assert.Equal(Monday.AddDays(13 * 7 + 6), to);
        Assert.Equal(39 * 7, to.DayNumber - from.DayNumber + 1);
        Assert.Equal(DayOfWeek.Monday, from.DayOfWeek);
        Assert.Equal(DayOfWeek.Sunday, to.DayOfWeek);
    }

    [Fact]
    public void GivenDates_AreWidenedToWholeWeeks()
    {
        var (from, to) = HeadsOnBillingRules.Resolve(Monday.AddDays(3), Monday.AddDays(9), Today);

        Assert.Equal(Monday, from);
        Assert.Equal(Monday.AddDays(13), to);
    }

    [Fact]
    public void AFromAfterTo_AndARangeOverTheMaximum_Are422()
    {
        Assert.Throws<RequestValidationException>(() => HeadsOnBillingRules.Resolve(Monday.AddDays(14), Monday, Today));
        Assert.Throws<RequestValidationException>(() => HeadsOnBillingRules.Resolve(Monday, Monday.AddDays(371), Today));
        Assert.Throws<RequestValidationException>(() => HeadsOnBillingRules.Resolve(Monday.AddDays(-300), null, Today));
        var (from, to) = HeadsOnBillingRules.Resolve(Monday, Monday.AddDays(371 - 1), Today);
        Assert.Equal(371, to.DayNumber - from.DayNumber + 1);
    }

    [Fact]
    public void OneCandidateOnTwoOverlappingAssignments_CountsOncePerWeek()
    {
        var person = Guid.NewGuid();
        var rows = Five(0, 27);
        rows.Add(Row(person, 0, 13));
        rows.Add(Row(person, 7, 27));

        var report = HeadsOnBillingRules.Build(rows, Monday, Monday.AddDays(27), Today);

        Assert.Equal(6, report.CandidateCount);
        Assert.Equal([6, 6, 6, 6], report.Weeks.Select(x => x.Heads!.Value));
    }

    [Fact]
    public void AnAssignmentCountsInEveryWeekItTouches_AndStopsAtItsEndDate()
    {
        var rows = Five(0, 27);
        rows.Add(Row(Guid.NewGuid(), 3, 8));   // Thursday of week one to Tuesday of week two (an early end already carries its last day)

        var report = HeadsOnBillingRules.Build(rows, Monday, Monday.AddDays(27), Today);

        Assert.Equal([6, 6, 5, 5], report.Weeks.Select(x => x.Heads!.Value));
    }

    [Fact]
    public void AnAssignmentStartingBeforeTheRange_IsCountedFromTheFirstWeek()
    {
        var rows = Five(-100, 400);

        var report = HeadsOnBillingRules.Build(rows, Monday, Monday.AddDays(13), Today);

        Assert.Equal([5, 5], report.Weeks.Select(x => x.Heads!.Value));
    }

    [Fact]
    public void AssignmentsOutsideTheRange_AreIgnored()
    {
        var rows = Five(0, 27);
        rows.Add(Row(Guid.NewGuid(), 100, 120));
        rows.Add(Row(Guid.NewGuid(), -50, -30));

        var report = HeadsOnBillingRules.Build(rows, Monday, Monday.AddDays(27), Today);

        Assert.Equal(5, report.CandidateCount);
    }

    [Fact]
    public void TheCurrentWeekAndFutureWeeks_AreFlagged()
    {
        var report = HeadsOnBillingRules.Build(Five(-14, 27), Monday.AddDays(-14), Monday.AddDays(13), Today);

        Assert.Equal([false, false, true, false], report.Weeks.Select(x => x.IsCurrent));
        Assert.Equal([false, false, false, true], report.Weeks.Select(x => x.IsFuture));
        Assert.Equal(ReportTypeConstants.Activity, report.ReportType);
    }

    [Fact]
    public void UnderFiveCandidates_TheReportIsReducedToItsN()
    {
        var rows = Five(0, 27).Take(4).ToList();

        var report = HeadsOnBillingRules.Build(rows, Monday, Monday.AddDays(27), Today);

        Assert.True(report.IsSuppressed);
        Assert.Equal(4, report.CandidateCount);
        Assert.All(report.Weeks, x => Assert.Null(x.Heads));
        Assert.Equal(4, report.Weeks.Count);
    }

    [Fact]
    public void ExactlyFiveCandidates_AreShown()
    {
        var report = HeadsOnBillingRules.Build(Five(0, 27), Monday, Monday.AddDays(27), Today);

        Assert.False(report.IsSuppressed);
        Assert.All(report.Weeks, x => Assert.Equal(5, x.Heads));
    }
}
