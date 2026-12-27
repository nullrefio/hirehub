using System.Globalization;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Queue.Utilities;

/// <summary>One ticket in a queue: when the rule makes it due (null when it has no clock), since when it has been waiting (the tie-break among tickets with no clock) and the sentence that says why.</summary>
public sealed record QueueEntry(Guid TicketId, DateTime? DueAt, DateTime Since, string Detail);

/// <summary>
/// The pure half of the queues (Chunk 60b, AGENCY-WORKFLOW-PLAN.md): the fixed numbers, the due moment of each rule and the order. Every queue is a fixed rule on data HireHub already has, never a setting:
/// <list type="bullet">
/// <item>Not contacted: an Active-stage ticket created more than 24 hours ago with no e-mail to the candidate, no message from staff in its conversation and no stage move by a person. Due 24 hours after it was created.</item>
/// <item>Awaiting client: the 58b "No reply" rule (waiting submittals older than <c>Company.SubmittalFeedbackHours</c>). Due when the window ended.</item>
/// <item>Past target: the 60a Late state of the stage clock. Due when the stage's target days ran out.</item>
/// <item>Interviews not scheduled: an Active ticket in an Interview or Onsite stage with no Scheduled panel starting in the future and no Open, unexpired slot offer. Due by the stage clock when it has one, else no due time (oldest in stage first).</item>
/// <item>Feedback owed: a Scheduled panel that ended at least <c>Company.FeedbackReminderAfterHours</c> hours ago (the first-reminder moment of 50a), has a kit and an interviewer who has not submitted a scorecard, on a ticket in an Active or OnHold stage. Due at that moment.</item>
/// <item>Credentials expiring: the 53b radar's items that expire within 30 days or have expired without a renewal, on the clinician's newest live ticket. Due on the expiry day.</item>
/// <item>Ending soon: the 54c queue's assignments (Active, last day today through +28 days) with no redeployment outcome logged yet, as My Desk lists them. Due on the last day.</item>
/// </list>
/// </summary>
public static class QueueRules
{
    /// <summary>Hours a new ticket may go without the candidate hearing from staff.</summary>
    public const int NotContactedHours = 24;

    /// <summary>The most tickets one queue holds; the radar and the ending-soon rule are capped at this many in any case.</summary>
    public const int MaxEntries = 5000;

    /// <summary>Largest page a queue returns.</summary>
    public const int MaxPageSize = 200;

    /// <summary>Tickets created before this moment and still uncontacted are in the Not contacted queue.</summary>
    public static DateTime NotContactedCutoff(DateTime nowUtc) => nowUtc.AddHours(-NotContactedHours);

    public static DateTime NotContactedDueAt(DateTime createdUtc) => createdUtc.AddHours(NotContactedHours);

    /// <summary>The feedback delay in hours, clamped like the reminder worker does (1 to 168, default 24 for a tenant with no company row).</summary>
    public static int FeedbackHours(int? configured) => configured is { } hours ? Math.Clamp(hours, 1, 168) : 24;

    /// <summary>Panels that ended at or before this moment are "owed".</summary>
    public static DateTime FeedbackOwedCutoff(DateTime nowUtc, int feedbackHours) => nowUtc.AddHours(-feedbackHours);

    public static DateTime DayStartUtc(DateOnly day) => day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    public static bool IsInterviewMilestone(StageMilestoneConstants milestone) => milestone is StageMilestoneConstants.Interview or StageMilestoneConstants.Onsite;

    /// <summary>The queue's order: due time first (the earliest, so the most overdue, leads), tickets with no due time after those, then the longest waiting, then the ticket id so pages never overlap.</summary>
    public static List<QueueEntry> Sort(IEnumerable<QueueEntry> entries)
        => entries.OrderBy(x => x.DueAt == null).ThenBy(x => x.DueAt).ThenBy(x => x.Since).ThenBy(x => x.TicketId).ToList();

    /// <summary>One entry per ticket: the earliest due time (then the earliest wait) wins, so a ticket with two late submittals appears once, with its worst.</summary>
    public static List<QueueEntry> OnePerTicket(IEnumerable<QueueEntry> entries)
        => entries.GroupBy(x => x.TicketId)
            .Select(g => g.OrderBy(x => x.DueAt == null).ThenBy(x => x.DueAt).ThenBy(x => x.Since).First())
            .ToList();

    /// <summary>A short length of time: "3d", "5h" or "20m" (never negative, minutes at the least).</summary>
    public static string Span(TimeSpan span)
    {
        if (span < TimeSpan.Zero)
            span = TimeSpan.Zero;
        if (span.TotalDays >= 1)
            return string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalDays}d");
        if (span.TotalHours >= 1)
            return string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalHours}h");
        return string.Create(CultureInfo.InvariantCulture, $"{Math.Max((int)span.TotalMinutes, 1)}m");
    }

    public static string NotContactedDetail(DateTime createdUtc, DateTime nowUtc)
        => $"No e-mail, message or stage move for {Span(nowUtc - createdUtc)} since it arrived";

    public static string AwaitingClientDetail(string? contactName, DateTime submittedUtc, DateTime nowUtc)
        => string.IsNullOrWhiteSpace(contactName)
            ? $"Sent {Span(nowUtc - submittedUtc)} ago, no reply"
            : $"Sent to {contactName.Trim()} {Span(nowUtc - submittedUtc)} ago, no reply";

    public static string PastTargetDetail(string stageName, int targetDays, DateTime dueUtc, DateTime nowUtc)
        => $"{stageName}: {Span(nowUtc - dueUtc)} past its {targetDays}-day target";

    public static string InterviewDetail(string stageName, DateTime enteredUtc, DateTime nowUtc)
        => $"Nothing booked; in {stageName} for {Span(nowUtc - enteredUtc)}";

    public static string FeedbackDetail(int interviewers, DateTime endedUtc, DateTime nowUtc)
        => interviewers == 1
            ? $"1 interviewer has not submitted feedback; the interview ended {Span(nowUtc - endedUtc)} ago"
            : $"{interviewers.ToString(CultureInfo.InvariantCulture)} interviewers have not submitted feedback; the interview ended {Span(nowUtc - endedUtc)} ago";

    public static string CredentialDetail(string typeName, int daysUntilExpiry, int others)
    {
        var when = daysUntilExpiry < 0
            ? $"expired {(-daysUntilExpiry).ToString(CultureInfo.InvariantCulture)}d ago"
            : daysUntilExpiry == 0 ? "expires today" : $"expires in {daysUntilExpiry.ToString(CultureInfo.InvariantCulture)}d";
        return others > 0 ? $"{typeName} {when} (and {others.ToString(CultureInfo.InvariantCulture)} more)" : $"{typeName} {when}";
    }

    public static string EndingDetail(int daysLeft)
        => daysLeft <= 0 ? "Assignment ends today" : $"Assignment ends in {daysLeft.ToString(CultureInfo.InvariantCulture)}d";

    public static string SavedViewDetail(string stageName, DateTime enteredUtc, DateTime nowUtc)
        => $"{stageName} for {Span(nowUtc - enteredUtc)}";

    /// <summary>The stage-clock due moment as the queues use it (the 60a rule), or null when the stage has no clock.</summary>
    public static DateTime? StageDueAt(StageKindConstants kind, int? targetDays, DateTime enteredUtc) => SlaClock.StageDueAt(kind, targetDays, enteredUtc);
}
