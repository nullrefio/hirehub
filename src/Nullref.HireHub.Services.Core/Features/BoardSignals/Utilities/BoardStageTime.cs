namespace Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;

/// <summary>
/// The one place "how long has this ticket been in its stage" is worked out (Chunk 52a Decision 5). The board's card signals and the
/// SLA report (AnalyticsService.GetTimeInStage, which the stale-candidate digest also reads) both call it, so they cannot disagree
/// about the number of days. Pure and static: the clock is a parameter (the repo has no TimeProvider), the same shape
/// FeedbackReminderService.SendReminders(DateTime) uses.
/// </summary>
public static class BoardStageTime
{
    /// <summary>A ticket is at target from TargetDays and over target once it is more than this many times TargetDays.</summary>
    public const double OverTargetFactor = 1.5;

    /// <summary>Whole and fractional days since the ticket entered its stage. Never negative (a stage entered "in the future" by
    /// clock skew counts as zero).</summary>
    public static double Days(DateTime enteredAtUtc, DateTime nowUtc) => Math.Max(0, (nowUtc - enteredAtUtc).TotalDays);

    /// <summary>Days shown to a person: the fractional value cut down to a whole number, as the SLA report has always done.</summary>
    public static int WholeDays(DateTime enteredAtUtc, DateTime nowUtc) => (int)Days(enteredAtUtc, nowUtc);

    /// <summary>The SLA report's "stalled": an Active-kind stage with a target, and more days in it than the target. This is looser
    /// than <see cref="BoardStageTimeStateConstants.Over"/> on purpose (Over is 1.5 x target); every Over card is stalled.</summary>
    public static bool IsStalled(StageKindConstants kind, int? targetDays, double days)
        => kind == StageKindConstants.Active && targetDays.HasValue && days > targetDays.Value;

    /// <summary>The card's stage-time state. NoTarget for a stage with no target (or a target of zero or less) and for every stage kind
    /// other than Active (OnHold is paused, the rest are closed). Otherwise Within below the target, AtTarget from the target up to and
    /// including 1.5 x target, and Over beyond that.</summary>
    public static BoardStageTimeStateConstants State(StageKindConstants kind, int? targetDays, double days)
    {
        if (kind != StageKindConstants.Active || targetDays is not > 0)
            return BoardStageTimeStateConstants.NoTarget;

        var target = targetDays.Value;
        if (days < target)
            return BoardStageTimeStateConstants.Within;

        return days <= target * OverTargetFactor ? BoardStageTimeStateConstants.AtTarget : BoardStageTimeStateConstants.Over;
    }

    /// <summary>The state for a ticket that entered its stage at <paramref name="enteredAtUtc"/>, at the clock <paramref name="nowUtc"/>.</summary>
    public static BoardStageTimeStateConstants State(StageKindConstants kind, int? targetDays, DateTime enteredAtUtc, DateTime nowUtc)
        => State(kind, targetDays, Days(enteredAtUtc, nowUtc));
}
