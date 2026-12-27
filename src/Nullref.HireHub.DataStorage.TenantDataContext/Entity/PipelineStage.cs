using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One column of the kanban board — a single stage within a Pipeline.
///
/// Name is the tenant's own label and may be anything; nothing in the product may branch on it.
/// <see cref="Kind"/> is the machine-readable lifecycle category (active / hired / rejected /
/// withdrawn / on-hold) and <see cref="Milestone"/> is the canonical hiring bucket used for
/// normalised reporting. Every query that asks "is this candidate still live" or "how many
/// reached offer" keys off those two, never off Name.
/// </summary>
public class PipelineStage : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 150;
        public const int CandidateFacingName = 150;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "PipelineStagePipelineIdOrdinal", columnIndex: 0, isUnique: true)]
    public Guid PipelineId { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    [IncludeFullTextSearch]
    public string Name { get; set; } = string.Empty;

    /// <summary>What a candidate-facing status page would call this stage. Null means the stage
    /// is internal and should not be shown externally at all.</summary>
    [MaxLength(MaxLengthValues.CandidateFacingName)]
    public string? CandidateFacingName { get; set; }

    /// <summary>Left-to-right position on the board. Unique within a Pipeline. Forward vs
    /// backward moves, and which stages were skipped, are decided by comparing Ordinal.</summary>
    [Required]
    [Indexed(name: "PipelineStagePipelineIdOrdinal", columnIndex: 1, isUnique: true)]
    public int Ordinal { get; set; }

    [Required]
    [Indexed]
    public StageKindConstants Kind { get; set; } = StageKindConstants.Active;

    [Required]
    public StageMilestoneConstants Milestone { get; set; }

    /// <summary>Marks this stage as a selection step — a point where candidates are filtered.
    /// Nothing reads this yet; it is captured now because which stages *were* selection
    /// procedures historically cannot be reconstructed later, and adverse-impact analysis needs
    /// per-procedure pass rates.</summary>
    [Required]
    public bool IsSelectionProcedure { get; set; }

    /// <summary>SLA target: how many days a candidate should sit here before it counts as
    /// stalled. Null means no target.</summary>
    public int? TargetDays { get; set; }

    /// <summary>Soft lower limit on the tickets in this column (Chunk 52c). Null means none. The board only hints ("below minimum"); nothing is
    /// blocked. Validated by the stage models: 0 &lt;= Min &lt;= Max when both are set.</summary>
    public int? MinTickets { get; set; }

    /// <summary>Soft upper limit on the tickets in this column (Chunk 52c). Null means none. The board shows the count over the limit in amber;
    /// a move into a full column is still allowed.</summary>
    public int? MaxTickets { get; set; }

    public virtual Pipeline? Pipeline { get; set; }
}
