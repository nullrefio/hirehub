namespace Nullref.HireHub.Services.Core.Features.Submittal.Utilities;

/// <summary>Small pure rules of submittals (Chunk 58a), testable without a database.</summary>
public static class SubmittalRules
{
    /// <summary>The default of <c>Company.SubmittalFeedbackHours</c> (Chunk 58b): hours a submittal may wait for the client's answer before it is "No reply". Used when the tenant has no Company row.</summary>
    public const int DefaultFeedbackHours = 48;

    /// <summary>The two states in which the agency is still waiting for the client.</summary>
    public static bool IsAwaitingClient(SubmittalStatusConstants status)
        => status is SubmittalStatusConstants.Sent or SubmittalStatusConstants.ClientReviewing;

    /// <summary>When the client's answer is on record after a status change: stamped with the time of the FIRST answer (Chunk 65a: later answers, such as ClientReviewing then InterviewRequested then Accepted, keep the first stamp, so the client response time is the time to respond, not the time to the latest answer);
    /// cleared when the submittal goes back to Sent (awaiting again, a fresh first answer follows); untouched by Withdrawn (an agency action, not an answer).</summary>
    public static DateTime? RespondedAtAfter(SubmittalStatusConstants status, DateTime? current, DateTime nowUtc) => status switch
    {
        SubmittalStatusConstants.Sent => null,
        SubmittalStatusConstants.Withdrawn => current,
        _ => current ?? nowUtc,
    };

    /// <summary>The 58b "awaiting" flag, shown as "No reply 3d": the submittal is still waiting for the client (Sent or Client reviewing) and was sent MORE than <paramref name="feedbackHours"/> hours before <paramref name="nowUtc"/>.
    /// Exactly <paramref name="feedbackHours"/> hours is not yet "no reply". One definition for the list, the client Summary, the desk and the automation trigger (the queries use <see cref="SubmittalQueries.NoReply"/>, the same rule).</summary>
    public static bool IsNoReply(SubmittalStatusConstants status, DateTime submittedAt, DateTime nowUtc, int feedbackHours = DefaultFeedbackHours)
        => IsAwaitingClient(status) && submittedAt < NoReplyCutoff(nowUtc, feedbackHours);

    /// <summary>A waiting submittal sent before this moment is "No reply".</summary>
    public static DateTime NoReplyCutoff(DateTime nowUtc, int feedbackHours) => nowUtc - TimeSpan.FromHours(feedbackHours);

    /// <summary>Whole days the submittal has waited (a day is 24 hours; never negative), for "No reply 3d".</summary>
    public static int DaysWaiting(DateTime submittedAt, DateTime nowUtc) => Math.Max(0, (int)Math.Floor((nowUtc - submittedAt).TotalDays));
}
