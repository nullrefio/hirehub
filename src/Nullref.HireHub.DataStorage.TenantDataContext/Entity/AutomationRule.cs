using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A tenant-configured "when X happens, do Y" policy (TIER0-CHUNK17-SPEC.md §4) — trigger + one
/// optional Condition, evaluated against the single ticket/candidate the trigger fired for, +
/// an ordered list of Actions. Tenant-wide by default; JobId narrows it to one job (null = every
/// job/pipeline), the same "null = global" convention StageTransition.FromStageId already
/// established (§0 Decision 11).
///
/// TriggerStageId/TriggerDays are plain columns directly on this entity, not a shared jsonb
/// config like TransitionRuleConfig — there are only two trigger-specific scalars across five
/// trigger kinds, so a shared all-nullable jsonb blob would be one indirection with nothing to
/// show for it (§4). TriggerStageId is only meaningful for TicketEnteredStage (null = "any
/// stage"); TriggerDays only for DaysInStageAtLeast. Both are ignored by every other trigger
/// kind. Neither is a foreign key — same bare-Guid reasoning SavedView.OwnerUserId documents —
/// the spec does not model TriggerStageId as a PipelineStage relationship.
///
/// Condition reuses TenantDataContext.Entity.FilterNode exactly as SavedView.FilterAst does
/// (CONVENTIONS.md A11) — the same Chunk 5 filter AST, evaluated against the one ticket the
/// trigger fired for (TIER0-CHUNK17-SPEC.md §0 Decision 2). Unlike SavedView.FilterAst, "no
/// condition configured" is a real, valid state here (null = unconditional, every
/// matching-trigger ticket fires), so this column is nullable.
/// </summary>
public class AutomationRule : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 150;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    [IncludeFullTextSearch]
    public string Name { get; set; } = string.Empty;

    /// <summary>Null means tenant-wide — applies across every job/pipeline.</summary>
    [Indexed]
    public Guid? JobId { get; set; }

    [Required]
    [Indexed(name: "AutomationRuleTriggerKindTriggerStageId", columnIndex: 0)]
    public AutomationTriggerKindConstants TriggerKind { get; set; }

    /// <summary>TicketEnteredStage only: null = "any stage". Ignored by every other trigger
    /// kind. Not a foreign key — see this class's own doc comment.</summary>
    [Indexed(name: "AutomationRuleTriggerKindTriggerStageId", columnIndex: 1)]
    public Guid? TriggerStageId { get; set; }

    /// <summary>DaysInStageAtLeast only. Ignored by every other trigger kind.</summary>
    public int? TriggerDays { get; set; }

    /// <summary>Null = unconditional — every matching-trigger ticket fires. See this class's
    /// own doc comment.</summary>
    public FilterNode? Condition { get; set; }

    [Required]
    public bool IsActive { get; set; } = true;

    public virtual List<AutomationAction> Actions { get; set; } = [];

    public virtual Job? Job { get; set; }
}
