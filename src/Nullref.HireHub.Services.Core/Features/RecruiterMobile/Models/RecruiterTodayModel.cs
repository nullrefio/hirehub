namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

/// <summary>
/// The recruiter app's home feed (<c>GET recruiter/today</c>, MOBILE-APP-PLAN.md sections 5.2 and 5.3): a prioritised action list. Every list is capped
/// at <c>RecruiterTodayService.SectionCap</c> items and carries the real total next to it ("12 stalled", of which the first 10 are listed).
///
/// <see cref="IsHiringManagerMode"/> is true for a user with neither <c>ViewKanbanBoard</c> nor <c>MoveTicketStage</c> tenant-wide (a hiring manager
/// or interviewer): then only <see cref="ToReview"/>, <see cref="ScorecardsOwed"/>, <see cref="OfferApprovals"/> are filled and the rest stay empty, so
/// the app can render "they open it, give thumbs up or down, and close it" from the same response.
/// </summary>
public class RecruiterTodayModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateTime GeneratedAt { get; set; }

    [Required]
    public bool IsHiringManagerMode { get; set; }

    /// <summary>The badge of the Today tab: the totals of every list below, with the unread conversations counted once each.</summary>
    [Required]
    public int ActionCount { get; set; }

    /// <summary>New applicants on my jobs: applications of the last 7 days still in an Applied-milestone stage, newest first.</summary>
    [Required]
    public List<RecruiterTicketCardModel> NewApplicants { get; set; } = [];

    [Required]
    public int NewApplicantsTotal { get; set; }

    /// <summary>Candidates stalled past their stage's TargetDays on my jobs, the longest overdue first.</summary>
    [Required]
    public List<RecruiterTicketCardModel> Stalled { get; set; } = [];

    [Required]
    public int StalledTotal { get; set; }

    /// <summary>Hiring-manager mode only: active candidates on jobs where I am the hiring manager that wait in an Applied or ApplicationReview stage, oldest first.</summary>
    [Required]
    public List<RecruiterTicketCardModel> ToReview { get; set; } = [];

    [Required]
    public int ToReviewTotal { get; set; }

    /// <summary>Interviews I sat on whose scorecard I have not submitted, the oldest first.</summary>
    [Required]
    public List<TodayScorecardDueModel> ScorecardsOwed { get; set; } = [];

    [Required]
    public int ScorecardsOwedTotal { get; set; }

    /// <summary>Offers waiting for my approval (only when I hold <c>ApproveOffer</c>; never one on a ticket where I submitted a scorecard).</summary>
    [Required]
    public List<TodayOfferApprovalModel> OfferApprovals { get; set; } = [];

    [Required]
    public int OfferApprovalsTotal { get; set; }

    /// <summary>My interviews today (in the caller's time zone), in time order.</summary>
    [Required]
    public List<TodayInterviewModel> InterviewsToday { get; set; } = [];

    [Required]
    public int InterviewsTodayTotal { get; set; }

    /// <summary>Documents in the credential wallets of the candidates on my open jobs that are expiring (30 days or fewer) or expired in the last 30 days, soonest first (phase 2). A document renewed
    /// by a newer one of the same type, or rejected, is not listed. Filled for recruiters only (never in hiring-manager mode).</summary>
    [Required]
    public List<TodayCredentialExpiringModel> CredentialsExpiring { get; set; } = [];

    [Required]
    public int CredentialsExpiringTotal { get; set; }

    /// <summary>Candidate conversations I am in with unread messages, the most recent first.</summary>
    [Required]
    public List<TodayUnreadConversationModel> UnreadMessages { get; set; } = [];

    /// <summary>Unread candidate messages in total (not conversations).</summary>
    [Required]
    public int UnreadMessagesTotal { get; set; }

    /// <summary>How many conversations have unread messages (at most 200 are counted).</summary>
    [Required]
    public int UnreadMessagesConversations { get; set; }
}

/// <summary>A scorecard I owe.</summary>
public class TodayScorecardDueModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid InterviewPanelId { get; set; }

    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string CandidateName { get; set; } = string.Empty;

    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    /// <summary>When the interview ended.</summary>
    [Required]
    public DateTime InterviewEndedAt { get; set; }
}

/// <summary>An offer waiting for my approval. The compensation is null unless I hold <c>ViewCompensation</c>.</summary>
public class TodayOfferApprovalModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid OfferId { get; set; }

    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string CandidateName { get; set; } = string.Empty;

    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    public decimal? CompensationAmount { get; set; }

    public string? CompensationCurrency { get; set; }

    [Required]
    public DateTime StartDate { get; set; }

    [Required]
    public DateTime SubmittedAt { get; set; }
}

/// <summary>An interview of mine today.</summary>
public class TodayInterviewModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid InterviewPanelId { get; set; }

    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string CandidateName { get; set; } = string.Empty;

    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    [Required]
    public DateTime ScheduledStart { get; set; }

    [Required]
    public DateTime ScheduledEnd { get; set; }

    /// <summary>Where it takes place, or the meeting link.</summary>
    public string? Location { get; set; }
}

/// <summary>A candidate's credential that is expiring or has just expired.</summary>
public class TodayCredentialExpiringModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid CredentialId { get; set; }

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string CandidateName { get; set; } = string.Empty;

    [Required]
    public string TypeName { get; set; } = string.Empty;

    [Required]
    public DateOnly ExpiresOn { get; set; }

    /// <summary>Days from today (UTC) to the expiry date; negative once expired.</summary>
    [Required]
    public int DaysLeft { get; set; }

    [Required]
    public bool IsExpired { get; set; }

    [Required]
    public CandidateCredentialStatusConstants Status { get; set; }
}

/// <summary>A conversation with a candidate that has messages I have not read.</summary>
public class TodayUnreadConversationModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid ConversationId { get; set; }

    [Required]
    public string Subject { get; set; } = string.Empty;

    public Guid? TicketId { get; set; }

    [Required]
    public int UnreadCount { get; set; }

    [Required]
    public DateTime LastMessageAt { get; set; }

    public string? LastMessagePreview { get; set; }
}
