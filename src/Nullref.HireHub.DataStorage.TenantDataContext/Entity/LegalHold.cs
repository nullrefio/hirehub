using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A litigation/charge hold protecting a Ticket or an entire Job's tickets from purge
/// (TIER0-CHUNK21-SPEC.md §0 Decisions 6-9, FEATURES.md §8.2). Not append-only in the strict
/// TicketStageTransition/JobEvent/AuditEntry sense — it has exactly one legitimate mutation:
/// closing (RecordKeepingService.CloseHold moves ClosedAt/ClosedByUserId from null to a real
/// value exactly once). A closed hold is never re-opened; a matter held again later opens a new
/// row instead, so "held, released, held again" survives as separate rows.
///
/// Checked only by RetentionPurgeService, never by the interactive DELETE /tickets/{id}
/// endpoint (Decision 9) — tombstoning a ticket destroys nothing a hold needs to protect
/// against, so gating the interactive endpoint on hold state would add a permission/visibility
/// coupling FEATURES.md never asks for, and would leak MatterRef to a caller who is not the
/// right audience for it.
/// </summary>
public class LegalHold : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int MatterRef = 200;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>What this hold protects — a single Ticket, or every Ticket under a Job
    /// (RecordKeepingService.IsHeld's Job-covers-its-tickets rule, Decision 6/9).</summary>
    [Required]
    [Indexed(name: "LegalHoldScopeScopeId", columnIndex: 0)]
    public LegalHoldScopeConstants Scope { get; set; }

    [Required]
    [Indexed(name: "LegalHoldScopeScopeId", columnIndex: 1)]
    public Guid ScopeId { get; set; }

    [Required]
    public DateTime OpenedAt { get; set; } = DateTime.UtcNow;

    [Required]
    public Guid OpenedByUserId { get; set; }

    /// <summary>The litigation/charge reference a compliance officer types in — required,
    /// same "an auditor asks why" reasoning AuditEntry.PurposeCode already established. An
    /// unlabeled hold is not useful evidence of anything.</summary>
    [Required]
    [MaxLength(MaxLengthValues.MatterRef)]
    public string MatterRef { get; set; } = string.Empty;

    /// <summary>Null while open. Set exactly once, by RecordKeepingService.CloseHold — a
    /// closed hold is never re-opened; a new matter reusing the same Scope/ScopeId opens a
    /// new row instead, so the history of "held, released, held again" survives as separate
    /// rows (TIER0-CHUNK21-SPEC.md §0 Decision 8).</summary>
    public DateTime? ClosedAt { get; set; }

    public Guid? ClosedByUserId { get; set; }
}
