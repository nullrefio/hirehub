namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A configured move between two stages of a Pipeline (TIER0-CHUNK16-SPEC.md §4) — pure
/// configuration, not history. FromStageId null means a global transition, matching from any
/// stage in the pipeline to ToStageId; a specific (non-null FromStageId) match to the same
/// ToStageId takes precedence over a global one when both exist (§0 Decision 8).
///
/// PipelineId is stored explicitly rather than inferred through FromStage/ToStage, because a
/// global transition has no FromStage to infer it from, and ToStage.PipelineId alone isn't
/// reliable once cross-pipeline stage reuse is even hypothetically possible — storing it
/// directly keeps the row self-describing and makes the uniqueness indexes provable without a
/// join.
///
/// Rows here carry no history obligation and may be deleted freely — unlike
/// TicketStageTransition, this is pure configuration, never referenced by history rows. Because
/// PipelineStage deletion is itself out of scope (TIER0-CHUNK1-SPEC.md §7), editing or removing a
/// transition/rule/effect can never orphan a ticket or rewrite history (see the spec's §1
/// "Explicitly out of scope" for the full reasoning).
/// </summary>
public class StageTransition : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 150;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    public Guid PipelineId { get; set; }

    /// <summary>Null means a global transition — matches from any stage in the pipeline.</summary>
    public Guid? FromStageId { get; set; }

    [Required]
    [Indexed]
    public Guid ToStageId { get; set; }

    /// <summary>Tenant-facing label, e.g. "Advance to Offer", "Reject".</summary>
    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public bool IsActive { get; set; } = true;

    public virtual Pipeline? Pipeline { get; set; }

    public virtual PipelineStage? FromStage { get; set; }

    public virtual PipelineStage? ToStage { get; set; }

    public virtual List<TransitionRule> Rules { get; set; } = [];

    public virtual List<TransitionEffect> Effects { get; set; } = [];
}
