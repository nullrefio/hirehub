using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// The per-execution audit log of one AutomationRule firing (TIER0-CHUNK17-SPEC.md §4/§0
/// Decision 8) — one row per (rule, ticket/candidate, firing). Load-bearing, not optional
/// polish: FEATURES.md §5.4 names this as one of four structural decisions to copy from JIRA
/// ("why did this candidate get rejected must be answerable"). Also the dedupe ledger for
/// time-based (DaysInStageAtLeast) firings (§0 Decision 7) — TriggeredAt is the dedupe key.
///
/// TicketId is null only for a CandidateCreated/TagApplied firing, which fires on Candidate, not
/// Ticket, and has no ticket yet. CandidateId is likewise null for a ticket-scoped firing whose
/// trigger has no candidate resolved at fire time in this row's own terms — resolved from the
/// ticket by the service layer where needed, not stored redundantly here beyond what the spec
/// specifies.
///
/// An AutomationRun has no independent meaning once its parent AutomationRule is gone — unlike
/// TicketStageTransition history, nothing outside this feature reads AutomationRun rows — so it
/// cascades on delete with its rule, the same reasoning that let StageTransition's own children
/// (TransitionRule/TransitionEffect) cascade.
/// </summary>
public class AutomationRun : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Error = 500;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "AutomationRunRuleTicketTriggeredAt", columnIndex: 0)]
    public Guid AutomationRuleId { get; set; }

    /// <summary>Null only for a CandidateCreated/TagApplied firing — those two trigger kinds
    /// fire on Candidate, not Ticket.</summary>
    [Indexed(name: "AutomationRunRuleTicketTriggeredAt", columnIndex: 1)]
    public Guid? TicketId { get; set; }

    public Guid? CandidateId { get; set; }

    [Required]
    public AutomationTriggerKindConstants TriggerKind { get; set; }

    /// <summary>UtcNow at firing — also the dedupe key for DaysInStageAtLeast firings (§0
    /// Decision 7): a firing is skipped when an AutomationRun already exists for
    /// (AutomationRuleId, TicketId) with TriggeredAt >= Ticket.CurrentStageEnteredAt.</summary>
    [Required]
    [Indexed]
    [Indexed(name: "AutomationRunRuleTicketTriggeredAt", columnIndex: 2)]
    public DateTime TriggeredAt { get; set; }

    [Required]
    public bool ConditionPassed { get; set; }

    /// <summary>Mirrors ITransitionEffectExecutionService's own per-effect result shape. Empty
    /// when ConditionPassed is false — no actions ran.</summary>
    [Required]
    public List<AutomationRunActionResult> ActionResults { get; set; } = [];

    /// <summary>The batch-cap rejection message (§0 Decision 15a) or an unexpected failure
    /// before any per-action try/catch could run.</summary>
    [MaxLength(MaxLengthValues.Error)]
    public string? Error { get; set; }

    public virtual AutomationRule? AutomationRule { get; set; }

    public virtual Ticket? Ticket { get; set; }

    public virtual Candidate? Candidate { get; set; }
}
