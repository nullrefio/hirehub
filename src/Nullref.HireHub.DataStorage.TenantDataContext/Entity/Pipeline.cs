namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// An ordered set of hiring stages a Job runs its candidates through. Replaces the old
/// hardcoded TicketStatusConstants enum: stages are per-tenant rows, so a tenant can rename or
/// add stages without a code change and a deploy.
///
/// Exactly one Pipeline per tenant carries IsDefault — enforced by a filtered unique index in
/// PipelineConfiguration and by PipelineService. A default pipeline with six stages is seeded
/// into every new tenant by TenantSeedDataService.
/// </summary>
public class Pipeline : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 150;
        public const int Description = 500;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    [IncludeFullTextSearch]
    public string Name { get; set; } = string.Empty;

    [MaxLength(MaxLengthValues.Description)]
    public string? Description { get; set; }

    /// <summary>The pipeline a new Job gets when none is specified. At most one per tenant.</summary>
    [Required]
    public bool IsDefault { get; set; }

    [Required]
    public bool IsActive { get; set; } = true;

    public virtual List<PipelineStage> Stages { get; set; } = [];
}
