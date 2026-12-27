namespace Nullref.HireHub.Services.Core.Features.Feedback.Utilities;

/// <summary>Pure timing rules of the overdue-interview-feedback reminders (Chunk 50a). N is Company.FeedbackReminderAfterHours.</summary>
public static class FeedbackReminderRules
{
    public const int FirstReminder = 1;
    public const int FinalReminder = 2;

    /// <summary>How long after the final reminder became due a panel is still looked at. It bounds the worker's work and stops a
    /// long-ended interview (a tenant switching the feature on, or a worker that was down for weeks) from producing a burst of
    /// emails about ancient interviews.</summary>
    public static readonly TimeSpan CatchUpWindow = TimeSpan.FromDays(2);

    /// <summary>Reminder 1 is due N hours after the interview ended.</summary>
    public static DateTime FirstDueAt(DateTime scheduledEnd, int afterHours) => scheduledEnd.AddHours(afterHours);

    /// <summary>Reminder 2 is due 3N hours after the interview ended.</summary>
    public static DateTime FinalDueAt(DateTime scheduledEnd, int afterHours) => scheduledEnd.AddHours(3L * afterHours);

    /// <summary>The oldest ScheduledEnd still worth looking at: the final reminder's due time plus <see cref="CatchUpWindow"/>.</summary>
    public static DateTime OldestScheduledEnd(DateTime nowUtc, int afterHours) => nowUtc.AddHours(-3L * afterHours).Subtract(CatchUpWindow);

    /// <summary>The reminder number that is due right now for a panel that ended at <paramref name="scheduledEnd"/>: 2 once 3N hours
    /// have passed, 1 once N hours have passed, otherwise null. The caller sends it unless that number was already sent, so a
    /// worker that was down past 3N sends only the final reminder (never both at once) and nobody ever gets a third.</summary>
    public static int? DueNumber(DateTime scheduledEnd, int afterHours, DateTime nowUtc)
    {
        if (nowUtc >= FinalDueAt(scheduledEnd, afterHours)) return FinalReminder;
        if (nowUtc >= FirstDueAt(scheduledEnd, afterHours)) return FirstReminder;
        return null;
    }
}
