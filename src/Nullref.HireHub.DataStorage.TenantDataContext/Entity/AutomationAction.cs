using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One ordered action an AutomationRule runs once its trigger fires and its optional Condition
/// passes (TIER0-CHUNK17-SPEC.md §4/§6). Config is a single shared, all-nullable-fields payload
/// (AutomationActionConfig), stored as jsonb — the same pattern TransitionEffect.Config already
/// established (Chunk 16), which itself follows SavedView.FilterAst/FilterNodeModel (Chunk 5).
///
/// An action has no meaning without its parent AutomationRule and is never independently
/// referenced, so it cascades on delete with it — the same "config of config, never
/// independently referenced" reasoning TransitionRule/TransitionEffect already established.
/// </summary>
public class AutomationAction : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed]
    public Guid AutomationRuleId { get; set; }

    [Required]
    public AutomationActionKindConstants ActionKind { get; set; }

    [Required]
    public AutomationActionConfig Config { get; set; } = null!;

    /// <summary>Execution order among this rule's actions.</summary>
    [Required]
    public int Ordinal { get; set; }

    public virtual AutomationRule? AutomationRule { get; set; }
}
