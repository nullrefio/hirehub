using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Notification.Utilities;

/// <summary>The two type lists of MOBILE-APP-PLAN.md sections 5.4 (recruiter) and 6.5 (candidate). The recruiter side is every value below
/// <see cref="CandidateRangeStart"/>.</summary>
public static class NotificationTypes
{
    public const int CandidateRangeStart = 20;

    public static readonly IReadOnlyList<NotificationTypeConstants> Recruiter =
    [
        NotificationTypeConstants.NewApplicant,
        NotificationTypeConstants.CandidateMessage,
        NotificationTypeConstants.ApprovalNeeded,
        NotificationTypeConstants.ScorecardDue,
        NotificationTypeConstants.StageStalled,
        NotificationTypeConstants.InterviewSoon,
        NotificationTypeConstants.CandidateActionDone,
        NotificationTypeConstants.CredentialsExpiring,
    ];

    public static readonly IReadOnlyList<NotificationTypeConstants> Candidate =
    [
        NotificationTypeConstants.StatusChanged,
        NotificationTypeConstants.InterviewInvite,
        NotificationTypeConstants.InterviewReminder,
        NotificationTypeConstants.OfferReceived,
        NotificationTypeConstants.NewMessage,
        NotificationTypeConstants.DocumentReviewed,
        NotificationTypeConstants.DocumentExpiring,
        NotificationTypeConstants.JobMatches,
        NotificationTypeConstants.AvailabilityCheck,
        NotificationTypeConstants.ReferralUpdate,
    ];

    public static bool IsCandidateType(NotificationTypeConstants type) => (int)type >= CandidateRangeStart;

    public static IReadOnlyList<NotificationTypeConstants> For(bool candidateSide) => candidateSide ? Candidate : Recruiter;
}

/// <summary>What a notification says: generic lock-screen copy plus the identifiers the app opens it with. Never put a name or anything clinical in here.</summary>
/// <param name="Title">Short and generic, at most <see cref="TenantEntity.Notification.MaxLengthValues.Title"/> characters.</param>
/// <param name="Body">Generic too, at most <see cref="TenantEntity.Notification.MaxLengthValues.Body"/> characters.</param>
/// <param name="Route">The app route that opens the thing (see <see cref="NotificationRoutes"/>).</param>
/// <param name="Data">Entity ids and the like (string values). <c>type</c>, <c>route</c> and <c>tenantSlug</c> are added by the publisher.</param>
public sealed record NotificationPayload(string Title, string Body, string Route, IReadOnlyDictionary<string, string?>? Data = null);

/// <summary>The app routes notifications open. Provisional until the Flutter router exists; the app maps the route and ids it receives.</summary>
public static class NotificationRoutes
{
    public const string RecruiterApprovals = "/recruiter/approvals";
    public const string RecruiterToday = "/recruiter/today";
    public const string RecruiterScorecards = "/recruiter/scorecards";
    public static string RecruiterScorecard(Guid interviewPanelId) => $"/recruiter/scorecards/{interviewPanelId}";
    public const string RecruiterInterviews = "/recruiter/interviews";
    public static string RecruiterJob(Guid jobId) => $"/recruiter/jobs/{jobId}";
    public static string RecruiterCandidate(Guid candidateId) => $"/recruiter/candidates/{candidateId}";
    public static string RecruiterConversation(Guid conversationId) => $"/recruiter/conversations/{conversationId}";

    public static string CandidateApplication(Guid ticketId) => $"/candidate/applications/{ticketId}";
    public static string CandidateSlotOffer(Guid offerId) => $"/candidate/interviews/slot-offers/{offerId}";
    public static string CandidateOffer(Guid offerId) => $"/candidate/offers/{offerId}";
    public static string CandidateConversation(Guid conversationId) => $"/candidate/messages/{conversationId}";
    public static string CandidateCredential(Guid credentialId) => $"/candidate/credentials/{credentialId}";
    public const string CandidateCredentials = "/candidate/credentials";
    public const string CandidateAvailability = "/candidate/availability";
    public const string CandidateJobMatches = "/candidate/job-matches";
    public const string CandidateReferrals = "/candidate/referrals";
}
