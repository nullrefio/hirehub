using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One rated ScorecardAttribute within a ScorecardSubmission — one row per (ScorecardSubmission,
/// ScorecardAttribute), schema-enforced via a unique index. Unlike InterviewKitFocusAttribute,
/// this IS a historical fact (someone's actual judgment about a candidate against this
/// attribute) — its FK to ScorecardAttribute is Restrict, not Cascade
/// (TIER0-CHUNK11-SPEC.md §4). ScorecardService.DeleteAttribute must check for any referencing
/// rating and reject the delete if found, the same shape OutcomeReasonService.Delete already
/// established for its own Restrict FK.
/// </summary>
public class ScorecardSubmissionRating : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "ScorecardSubmissionRatingScorecardSubmissionIdScorecardAttributeId", columnIndex: 0, isUnique: true)]
    public Guid ScorecardSubmissionId { get; set; }

    [Required]
    [Indexed(name: "ScorecardSubmissionRatingScorecardSubmissionIdScorecardAttributeId", columnIndex: 1, isUnique: true)]
    public Guid ScorecardAttributeId { get; set; }

    [Required]
    public ScorecardRatingConstants Rating { get; set; }

    public virtual ScorecardSubmission? ScorecardSubmission { get; set; }

    public virtual ScorecardAttribute? ScorecardAttribute { get; set; }
}
