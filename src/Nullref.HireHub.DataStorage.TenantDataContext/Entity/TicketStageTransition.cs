namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One movement of a Ticket between stages. <b>Append-only: never updated, never deleted.</b>
///
/// This table is the source of truth for the whole reporting surface — time in stage, funnel
/// pass-through, time to hire, source effectiveness, stalled-candidate alerts. None of it can be
/// backfilled from Ticket.CurrentStageId, which only knows where a candidate is *now*. If a row
/// is missing here the corresponding history is gone permanently.
///
/// Ticket.CurrentStageId and CurrentStageEnteredAt are a denormalised cache of the newest row,
/// written in the same transaction so the board can colour cards by age without a join per card.
/// </summary>
public class TicketStageTransition : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Note = 1000;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "TicketStageTransitionTicketIdOccurredAt", columnIndex: 0)]
    public Guid TicketId { get; set; }

    /// <summary>Null on the ticket's initial transition, i.e. when the candidate entered the
    /// pipeline.</summary>
    public Guid? FromStageId { get; set; }

    [Required]
    [Indexed(name: "TicketStageTransitionToStageIdOccurredAt", columnIndex: 0)]
    public Guid ToStageId { get; set; }

    [Required]
    [Indexed(name: "TicketStageTransitionTicketIdOccurredAt", columnIndex: 1)]
    [Indexed(name: "TicketStageTransitionToStageIdOccurredAt", columnIndex: 1)]
    public DateTime OccurredAt { get; set; }

    /// <summary>Who moved it. Null only for system-initiated moves.</summary>
    public Guid? ActorUserId { get; set; }

    /// <summary>True for a synthetic row written because a stage was jumped over. Without these,
    /// "reached stage N or later" is uncomputable and intermediate stage counts are silently
    /// inflated. Every skip row shares the OccurredAt of the real move that caused it.</summary>
    [Required]
    public bool WasSkipped { get; set; }

    [Required]
    public bool IsAutomated { get; set; }

    [MaxLength(MaxLengthValues.Note)]
    public string? Note { get; set; }

    /// <summary>Set only when this transition targets a Rejected- or Withdrawn-kind stage
    /// (TIER0-CHUNK9-SPEC.md §0 Decision 1/2); null on every other move, mandatory-enforced
    /// (Rejected) or optional (Withdrawn) by TicketService.MoveStage, not by a database
    /// constraint (the same "cap enforced in the service" style TIER0-CHUNK7-SPEC.md's
    /// 25-question cap already uses). Restrict on delete — see TicketStageTransitionConfiguration
    /// for why this differs from OutcomeReason.DefaultEmailTemplateId's SetNull.</summary>
    public Guid? OutcomeReasonId { get; set; }

    public virtual Ticket? Ticket { get; set; }

    public virtual PipelineStage? FromStage { get; set; }

    public virtual PipelineStage? ToStage { get; set; }

    public virtual OutcomeReason? OutcomeReason { get; set; }
}
