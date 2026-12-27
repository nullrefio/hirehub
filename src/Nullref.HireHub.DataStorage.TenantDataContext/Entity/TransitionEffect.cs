using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One best-effort action a StageTransition runs after the move commits
/// (TIER0-CHUNK16-SPEC.md §4/§6/§0 Decision 10). Config is a single shared, all-nullable-fields
/// payload (TransitionEffectConfigModel), stored as jsonb via an EF value converter — the same
/// pattern SavedView.FilterAst/FilterNodeModel established (Chunk 5).
///
/// Effects run in Ordinal order, after MoveStage's own SaveChangesAsync has committed the
/// transition — a failing effect is logged and skipped, never rolling back or blocking the
/// already-committed move.
///
/// An effect has no meaning without its parent StageTransition and is never independently
/// referenced, so it cascades on delete with it — unlike StageTransition itself, which may be
/// deleted freely without touching history.
/// </summary>
public class TransitionEffect : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed]
    public Guid StageTransitionId { get; set; }

    [Required]
    public EffectKindConstants EffectKind { get; set; }

    [Required]
    public TransitionEffectConfig Config { get; set; } = null!;

    /// <summary>Execution order — see TIER0-CHUNK16-SPEC.md §0 Decision 10.</summary>
    [Required]
    public int Ordinal { get; set; }

    public virtual StageTransition? StageTransition { get; set; }
}
