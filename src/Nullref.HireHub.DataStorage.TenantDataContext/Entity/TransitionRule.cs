using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One predicate a StageTransition must satisfy before MoveStage allows the move
/// (TIER0-CHUNK16-SPEC.md §4/§5). Config is a single shared, all-nullable-fields payload
/// (TransitionRuleConfigModel), stored as jsonb via an EF value converter — the exact pattern
/// SavedView.FilterAst/FilterNodeModel already established (Chunk 5), not a discriminated union of
/// per-RuleKind subclasses.
///
/// A rule has no meaning without its parent StageTransition and is never independently
/// referenced, so it cascades on delete with it — unlike StageTransition itself, which may be
/// deleted freely without touching history.
/// </summary>
public class TransitionRule : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int ErrorMessage = 300;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed]
    public Guid StageTransitionId { get; set; }

    [Required]
    public RuleKindConstants RuleKind { get; set; }

    [Required]
    public RulePhaseConstants Phase { get; set; }

    [Required]
    public TransitionRuleConfig Config { get; set; } = null!;

    /// <summary>Evaluation/display order among this transition's rules.</summary>
    [Required]
    public int Ordinal { get; set; }

    /// <summary>Overrides the rule kind's default failure message when set.</summary>
    [MaxLength(MaxLengthValues.ErrorMessage)]
    public string? ErrorMessage { get; set; }

    public virtual StageTransition? StageTransition { get; set; }
}
