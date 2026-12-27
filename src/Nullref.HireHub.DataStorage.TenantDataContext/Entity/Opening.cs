using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A single authorised headcount slot on a Job (FEATURES.md §3.4, TIER0-CHUNK4-SPEC.md). One Job
/// can have many Openings — the evergreen-role case: one "Support Engineer" Job, eight Openings,
/// each approved, opened, and filled independently, which is what makes time-to-fill computable
/// per headcount instead of averaged across the whole Job. A Ticket is never linked to an Opening
/// during the pipeline — only at hire time, when TicketService.MoveStage asks the caller which
/// specific Opening a Hired-stage transition fills. See TIER0-CHUNK4-SPEC.md §0.
/// </summary>
public class Opening : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int OpeningCode = 40;
        public const int CloseReason = 500;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "OpeningJobIdApprovalStatus", columnIndex: 0)]
    public Guid JobId { get; set; }

    /// <summary>Service-generated ("OPN-{n}"), unique per tenant schema. Unlike AuditEntry's
    /// SequenceNumber, this has a unique index but no advisory-lock serialization — a duplicate
    /// under a rare concurrent-create race is a retryable unique-constraint violation, not a
    /// broken evidentiary chain, so the heavier locking machinery Chunk 3 built for the audit log
    /// is not justified here. See TIER0-CHUNK4-SPEC.md §0.</summary>
    [Required]
    [MaxLength(MaxLengthValues.OpeningCode)]
    [Indexed(isUnique: true)]
    public string OpeningCode { get; set; } = string.Empty;

    [Required]
    [Indexed(name: "OpeningJobIdApprovalStatus", columnIndex: 1)]
    public OpeningApprovalStatusConstants ApprovalStatus { get; set; } = OpeningApprovalStatusConstants.Pending;

    public DateTime? ApprovedAt { get; set; }

    public Guid? ApprovedByUserId { get; set; }

    public DateTime? OpenedAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    /// <summary>Free text for now — FEATURES.md §9 names a dedicated OutcomeReason entity for
    /// typed, tenant-configurable decline/close reasons; that's real feature work for whichever
    /// later chunk builds offers/outcomes. Migrate to an OutcomeReasonId when it ships.</summary>
    [MaxLength(MaxLengthValues.CloseReason)]
    public string? CloseReason { get; set; }

    /// <summary>Set only by TicketService.MoveStage, only on a Hired-stage transition, only when
    /// the caller names this Opening explicitly. Null means unfilled/open. Bare Guid, no FK — see
    /// OpeningConfiguration for why.</summary>
    public Guid? FilledByTicketId { get; set; }

    public virtual Job? Job { get; set; }
}
