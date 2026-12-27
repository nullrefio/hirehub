using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.CandidateAvailability;

/// <summary>Chunk 66a: the bench rule (Decision 66a-3), pure. "Now" is 2026-10-29 12:00 UTC, the horizon 30 days unless a test says otherwise.</summary>
public class BenchRulesTests
{
    private static readonly DateTime Now = new(2026, 10, 29, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = new(2026, 10, 29);
    private static readonly DateTime Fresh = Now.AddDays(-3);

    private static DateOnly D(int offset) => Today.AddDays(offset);

    private static IReadOnlyList<AvailabilityWindowModel> W(int from, int to) => [new AvailabilityWindowModel { From = D(from), To = D(to) }];

    private static BusySpan Busy(int start, int end) => new(D(start), D(end));

    private static BenchResult Evaluate(IReadOnlyList<AvailabilityWindowModel> windows, DateTime? confirmedAt = null, IReadOnlyList<BusySpan>? busy = null, int horizon = 30)
        => BenchRules.Evaluate(windows, confirmedAt ?? Fresh, busy ?? [], Today, horizon, Now);

    [Fact]
    public void AWindowInsideTheHorizon_IsOnTheBench_FromItsStart()
    {
        var result = Evaluate(W(5, 60));

        Assert.Equal(BenchOutcome.OnBench, result.Outcome);
        Assert.Equal(D(5), result.FreeFrom);
    }

    [Fact]
    public void AWindowThatAlreadyStarted_IsFreeFromToday()
    {
        var result = Evaluate(W(-20, 40));

        Assert.Equal(BenchOutcome.OnBench, result.Outcome);
        Assert.Equal(Today, result.FreeFrom);
    }

    [Fact]
    public void AWindowStartingOnTheLastDayOfTheHorizon_Counts_AndTheDayAfterDoesNot()
    {
        Assert.Equal(BenchOutcome.OnBench, Evaluate(W(30, 90)).Outcome);
        Assert.Equal(BenchOutcome.NoWindow, Evaluate(W(31, 90)).Outcome);
    }

    [Fact]
    public void AWindowEndingToday_Counts_AndOneEndingYesterdayDoesNot()
    {
        Assert.Equal(BenchOutcome.OnBench, Evaluate(W(-40, 0)).Outcome);
        Assert.Equal(BenchOutcome.NoWindow, Evaluate(W(-40, -1)).Outcome);
    }

    [Fact]
    public void NoWindows_IsNoWindow()
    {
        Assert.Equal(BenchOutcome.NoWindow, Evaluate([]).Outcome);
    }

    [Fact]
    public void Confirmed30DaysAgoExactly_IsStale_And29DaysAgoIsNot()
    {
        Assert.Equal(BenchOutcome.Stale, Evaluate(W(5, 60), confirmedAt: Now.AddDays(-30)).Outcome);
        Assert.Equal(BenchOutcome.OnBench, Evaluate(W(5, 60), confirmedAt: Now.AddDays(-29)).Outcome);
    }

    [Fact]
    public void Stale_IsCheckedBeforeTheWindows()
    {
        Assert.Equal(BenchOutcome.Stale, Evaluate([], confirmedAt: Now.AddDays(-45)).Outcome);
    }

    [Fact]
    public void AnAssignmentCoveringTheWindowStartButEndingInsideTheHorizon_LeavesThePersonOnTheBenchFromTheDayAfter()
    {
        var result = Evaluate(W(0, 90), busy: [Busy(-30, 12)]);

        Assert.Equal(BenchOutcome.OnBench, result.Outcome);
        Assert.Equal(D(13), result.FreeFrom);
    }

    [Fact]
    public void AnAssignmentThatCoversTheWholeHorizon_IsBusy()
    {
        var result = Evaluate(W(5, 25), busy: [Busy(-35, 55)]);

        Assert.Equal(BenchOutcome.Busy, result.Outcome);
        Assert.Null(result.FreeFrom);
    }

    [Fact]
    public void AnAssignmentEndingOnTheLastDayOfTheHorizon_IsBusy_AndOneEndingTheDayBeforeIsNot()
    {
        Assert.Equal(BenchOutcome.Busy, Evaluate(W(0, 90), busy: [Busy(-10, 30)]).Outcome);
        Assert.Equal(BenchOutcome.OnBench, Evaluate(W(0, 90), busy: [Busy(-10, 29)]).Outcome);
    }

    [Fact]
    public void AnAssignmentStartingAfterTheWindowStart_LeavesTheFirstDaysFree()
    {
        var result = Evaluate(W(2, 90), busy: [Busy(10, 80)]);

        Assert.Equal(BenchOutcome.OnBench, result.Outcome);
        Assert.Equal(D(2), result.FreeFrom);
    }

    [Fact]
    public void BackToBackAssignments_AreWalkedOneAfterTheOther()
    {
        var result = Evaluate(W(0, 90), busy: [Busy(-20, 6), Busy(7, 14), Busy(15, 20)]);

        Assert.Equal(BenchOutcome.OnBench, result.Outcome);
        Assert.Equal(D(21), result.FreeFrom);
    }

    [Fact]
    public void BackToBackAssignmentsGivenOutOfOrder_AreWalkedToo()
    {
        var result = Evaluate(W(0, 90), busy: [Busy(15, 20), Busy(-20, 6), Busy(7, 14)]);

        Assert.Equal(D(21), result.FreeFrom);
    }

    [Fact]
    public void AGapBetweenAssignments_IsFree()
    {
        var result = Evaluate(W(0, 90), busy: [Busy(-20, 6), Busy(9, 40)]);

        Assert.Equal(D(7), result.FreeFrom);
    }

    [Fact]
    public void TheEarliestFreeDayAcrossWindowsWins()
    {
        IReadOnlyList<AvailabilityWindowModel> windows = [new() { From = D(20), To = D(40) }, new() { From = D(3), To = D(10) }];

        var result = Evaluate(windows);

        Assert.Equal(D(3), result.FreeFrom);
    }

    [Fact]
    public void AFreeDayAfterTheWindowEnds_DoesNotCount()
    {
        // The only gap in the assignment is after the window closes.
        var result = Evaluate(W(0, 10), busy: [Busy(-5, 12)]);

        Assert.Equal(BenchOutcome.Busy, result.Outcome);
    }

    [Fact]
    public void AShorterHorizon_ChangesTheAnswer()
    {
        Assert.Equal(BenchOutcome.NoWindow, Evaluate(W(20, 60), horizon: 14).Outcome);
        Assert.Equal(BenchOutcome.OnBench, Evaluate(W(20, 60), horizon: 30).Outcome);
        Assert.Equal(BenchOutcome.Busy, Evaluate(W(0, 60), busy: [Busy(-5, 15)], horizon: 14).Outcome);
    }
}
