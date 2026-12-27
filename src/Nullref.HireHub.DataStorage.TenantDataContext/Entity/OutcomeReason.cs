using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A validator-enforced reason for a ticket exiting the pipeline (TIER0-CHUNK9-SPEC.md §0
/// Decision 1/2) — recorded on <see cref="TicketStageTransition.OutcomeReasonId"/>, not on
/// Ticket or Candidate, because it belongs to the specific exit event, not to the person (a
/// candidate can be rejected from one Ticket and, a year later, rejected again from a new one).
///
/// StageKind reuses the existing StageKindConstants enum directly, restricted at the service
/// layer (OutcomeReasonService) to Rejected/Withdrawn only — the column itself is the full
/// StageKindConstants type, not a narrower new enum, so the restriction is a validation rule,
/// not a schema constraint. Hired is deliberately excluded (Decision 1) — a hire's explanation is
/// the Scorecard/Offer record a later chunk builds, not a short reason code.
/// </summary>
public class OutcomeReason : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 200;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [Indexed]
    public StageKindConstants StageKind { get; set; }

    /// <summary>Optional convenience default (Decision 6) — selecting this reason on a stage move
    /// does not itself send anything; the UI (design-only) may pre-select this template when a
    /// recruiter chooses to send a follow-up email. SetNull on delete — see
    /// OutcomeReasonConfiguration for why this differs from TicketStageTransition's own FK to
    /// this entity.</summary>
    public Guid? DefaultEmailTemplateId { get; set; }

    public virtual EmailTemplate? DefaultEmailTemplate { get; set; }
}
