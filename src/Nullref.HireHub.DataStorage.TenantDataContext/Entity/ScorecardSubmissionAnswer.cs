namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One answered CustomQuestion within a ScorecardSubmission — one row per (ScorecardSubmission,
/// CustomQuestion), schema-enforced via a unique index. Same historical-fact reasoning as
/// ScorecardSubmissionRating: its FK to CustomQuestion is Restrict, not Cascade — a question with
/// real answers against it cannot be deleted (TIER0-CHUNK11-SPEC.md §4).
/// </summary>
public class ScorecardSubmissionAnswer : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "ScorecardSubmissionAnswerScorecardSubmissionIdCustomQuestionId", columnIndex: 0, isUnique: true)]
    public Guid ScorecardSubmissionId { get; set; }

    [Required]
    [Indexed(name: "ScorecardSubmissionAnswerScorecardSubmissionIdCustomQuestionId", columnIndex: 1, isUnique: true)]
    public Guid CustomQuestionId { get; set; }

    [Required]
    [MaxLengthUnbounded]
    public string AnswerText { get; set; } = string.Empty;

    public virtual ScorecardSubmission? ScorecardSubmission { get; set; }

    public virtual CustomQuestion? CustomQuestion { get; set; }
}
