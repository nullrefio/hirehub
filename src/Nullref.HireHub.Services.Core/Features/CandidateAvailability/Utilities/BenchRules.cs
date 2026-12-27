using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;

namespace Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;

/// <summary>A stretch of days (both ends included) taken by one non-Cancelled assignment of the person.</summary>
public readonly record struct BusySpan(DateOnly Start, DateOnly End);

/// <summary>Why a person is on or off the bench. Grouping enum, no attributes (CONVENTIONS.md A3).</summary>
public enum BenchOutcome
{
    OnBench = 0,
    NoWindow = 1,
    Stale = 2,
    Busy = 3,
}

/// <summary>The outcome, and for <see cref="BenchOutcome.OnBench"/> the first free day inside the horizon.</summary>
public readonly record struct BenchResult(BenchOutcome Outcome, DateOnly? FreeFrom);

/// <summary>
/// The bench rule of Chunk 66a (DATA-INSIGHTS-CHUNK66-SPEC.md Decision 66a-3), pure so it is testable without a database. A person is on the bench for a horizon of H days from today when their availability
/// is fresh (confirmed less than <see cref="AvailabilityRules.StaleAfterDays"/> days ago) and some availability window that touches [today, today + H] has a first free day inside both the window and the horizon.
/// The first free day starts at the later of the window start and today and is pushed past the end of every assignment that covers it (any non-Cancelled one, Scheduled or Active; an early end already
/// overwrote the stored end date). Nothing about the job of an assignment is used. Checks run in this order: stale, then no window in the horizon, then busy.
/// </summary>
public static class BenchRules
{
    public const int DefaultHorizonDays = 30;
    public const int MinHorizonDays = 1;
    public const int MaxHorizonDays = 180;

    public static BenchResult Evaluate(IReadOnlyList<AvailabilityWindowModel> windows, DateTime confirmedAt, IReadOnlyList<BusySpan> busy, DateOnly today, int horizonDays, DateTime nowUtc)
    {
        if (AvailabilityRules.IsStale(confirmedAt, nowUtc))
            return new BenchResult(BenchOutcome.Stale, null);

        var horizonEnd = today.AddDays(horizonDays);
        var touching = windows.Where(w => w.From <= horizonEnd && w.To >= today).ToList();
        if (touching.Count == 0)
            return new BenchResult(BenchOutcome.NoWindow, null);

        DateOnly? earliest = null;
        foreach (var window in touching)
        {
            var free = FirstFreeDay(window.From > today ? window.From : today, busy);
            var limit = window.To < horizonEnd ? window.To : horizonEnd;
            if (free <= limit && (earliest == null || free < earliest))
                earliest = free;
        }

        return earliest == null ? new BenchResult(BenchOutcome.Busy, null) : new BenchResult(BenchOutcome.OnBench, earliest);
    }

    /// <summary>The first day from <paramref name="from"/> that no span covers; back-to-back spans are walked one after the other.</summary>
    private static DateOnly FirstFreeDay(DateOnly from, IReadOnlyList<BusySpan> busy)
    {
        var day = from;
        bool moved;
        do
        {
            moved = false;
            foreach (var span in busy)
            {
                if (span.Start <= day && day <= span.End)
                {
                    day = span.End.AddDays(1);
                    moved = true;
                }
            }
        }
        while (moved);

        return day;
    }
}
