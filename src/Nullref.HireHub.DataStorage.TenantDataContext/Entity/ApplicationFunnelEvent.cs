using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One per-question drop-off telemetry event on the anonymous public application flow
/// (TIER0-CHUNK7-SPEC.md §0 Decision 9). <b>Append-only: never updated, never deleted</b> — same
/// discipline TicketStageTransition/AuditEntry/JobEvent already established. SessionId is a
/// client-generated, bare Guid created once per form load, never tied to any Candidate/
/// UserAccount — it exists purely to correlate one visitor's events, including visitors who
/// never submit and are never otherwise identified. CustomFieldId is null for a flow-level event
/// (Started/Submitted) and set for QuestionViewed/QuestionAnswered.
///
/// Deliberately no FK to CustomField — see ApplicationFunnelEventConfiguration's own comment for
/// why (the AuditableEntityBase/anonymous-write risk TIER0-CHUNK7-SPEC.md §2 flagged, confirmed
/// harmless this chunk — see this project's AGENTS.md).
/// </summary>
public class ApplicationFunnelEvent : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "ApplicationFunnelEventJobIdSessionId", columnIndex: 0)]
    public Guid JobId { get; set; }

    [Required]
    [Indexed(name: "ApplicationFunnelEventJobIdSessionId", columnIndex: 1)]
    public Guid SessionId { get; set; }

    /// <summary>null for a flow-level event (Started/Submitted); set for QuestionViewed/
    /// QuestionAnswered.</summary>
    public Guid? CustomFieldId { get; set; }

    [Required]
    public ApplicationFunnelEventTypeConstants EventType { get; set; }

    [Required]
    public DateTime OccurredAt { get; set; }

    public virtual Job? Job { get; set; }
}
