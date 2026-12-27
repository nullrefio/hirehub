using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One interviewer's feedback form for one InterviewKit — one row per (InterviewKit,
/// InterviewerUserId), schema-enforced via a unique index (TIER0-CHUNK11-SPEC.md §0 Decision 6).
/// Draft until explicitly Submitted; once Submitted, immutable — no "unsubmit and revise", the
/// same commitment device the Decision 6 visibility gate exists to protect.
/// </summary>
public class ScorecardSubmission : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "ScorecardSubmissionInterviewKitIdInterviewerUserId", columnIndex: 0, isUnique: true)]
    public Guid InterviewKitId { get; set; }

    /// <summary>Bare Guid, no FK — same reasoning TicketEmail.SentByUserId/
    /// TicketStageTransition.ActorUserId already use.</summary>
    [Required]
    [Indexed(name: "ScorecardSubmissionInterviewKitIdInterviewerUserId", columnIndex: 1, isUnique: true)]
    public Guid InterviewerUserId { get; set; }

    [Required]
    public ScorecardSubmissionStatusConstants Status { get; set; } = ScorecardSubmissionStatusConstants.Draft;

    /// <summary>Null until Submit — an incomplete Draft need not have picked an overall
    /// recommendation yet.</summary>
    public ScorecardRatingConstants? OverallRecommendation { get; set; }

    [MaxLengthUnbounded]
    public string? GeneralNotes { get; set; }

    public DateTime? SubmittedAt { get; set; }

    public virtual InterviewKit? InterviewKit { get; set; }

    public virtual ICollection<ScorecardSubmissionRating> Ratings { get; set; } = new List<ScorecardSubmissionRating>();

    public virtual ICollection<ScorecardSubmissionAnswer> Answers { get; set; } = new List<ScorecardSubmissionAnswer>();
}
