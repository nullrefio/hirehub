using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;

namespace Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;

/// <summary>
/// The SLA clock (Chunk 60a, AGENCY-WORKFLOW-PLAN.md): "how long until this one is late?". Two clocks, one rule for the state.
/// The STAGE clock is due <c>CurrentStageEnteredAt + TargetDays</c> calendar days (no business-hours calendar yet), for an Active-kind stage with a target only: a stage with no target, an OnHold stage
/// (the clock is paused) and every closed stage have no clock. The SUBMITTAL clock is due <c>SubmittedAt + Company.SubmittalFeedbackHours</c> hours while the client has not answered.
/// Pure and static, the clock a parameter (the repo has no TimeProvider). The board's card signals, the pipeline grid's "Due first" sort and the Angular pill all use these boundaries.
/// </summary>
public static class SlaClock
{
    /// <summary>A clock is "due soon" when less than this remains.</summary>
    public static readonly TimeSpan DueSoonWindow = TimeSpan.FromHours(24);

    /// <summary>Keeps a nonsense target (a typo of 99999999 days) from overflowing a date: 100 years is already "never".</summary>
    public const int MaxTargetDays = 36_500;

    /// <summary>When a ticket entered at <paramref name="enteredAtUtc"/> is due to leave its stage; null when the stage has no clock (not Active-kind, no target, or a target of zero or less).</summary>
    public static DateTime? StageDueAt(StageKindConstants kind, int? targetDays, DateTime enteredAtUtc)
        => kind == StageKindConstants.Active && targetDays is > 0 ? enteredAtUtc.AddDays(Math.Min(targetDays.Value, MaxTargetDays)) : null;

    /// <summary>When the client's answer to a submittal is due; null once the client has answered or it was withdrawn (only Sent and Client reviewing are waiting). A feedback window of zero or less is read as the default.</summary>
    public static DateTime? SubmittalDueAt(SubmittalStatusConstants status, DateTime submittedAtUtc, int feedbackHours)
        => SubmittalRules.IsAwaitingClient(status)
            ? submittedAtUtc.AddHours(feedbackHours > 0 ? feedbackHours : SubmittalRules.DefaultFeedbackHours)
            : null;

    /// <summary>Late once <paramref name="nowUtc"/> is after the due moment (exactly at it is still "due soon"); due soon when less than 24 hours remain; otherwise on track (exactly 24 hours remaining is on track).</summary>
    public static BoardDueStateConstants State(DateTime dueAtUtc, DateTime nowUtc)
    {
        if (nowUtc > dueAtUtc)
            return BoardDueStateConstants.Late;

        return dueAtUtc - nowUtc < DueSoonWindow ? BoardDueStateConstants.DueSoon : BoardDueStateConstants.OnTrack;
    }

    /// <summary>The state of a clock that may not exist: null when there is no due time.</summary>
    public static BoardDueStateConstants? StateOrNull(DateTime? dueAtUtc, DateTime nowUtc) => dueAtUtc is { } due ? State(due, nowUtc) : null;
}
