namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One rateable attribute within a ScorecardCategory — capped at 6 per category, enforced in
/// ScorecardService, not the schema (TIER0-CHUNK11-SPEC.md §0 Decision 4).
/// </summary>
public class ScorecardAttribute : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 200;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "ScorecardAttributeScorecardCategoryIdDisplayOrder", columnIndex: 0)]
    public Guid ScorecardCategoryId { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [Indexed(name: "ScorecardAttributeScorecardCategoryIdDisplayOrder", columnIndex: 1)]
    public int DisplayOrder { get; set; }

    public virtual ScorecardCategory? ScorecardCategory { get; set; }
}
