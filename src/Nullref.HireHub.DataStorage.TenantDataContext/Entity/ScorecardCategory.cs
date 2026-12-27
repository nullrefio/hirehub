namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One grouping section on a Scorecard — capped at 4 per Scorecard, enforced in
/// ScorecardService, not the schema (TIER0-CHUNK11-SPEC.md §0 Decision 4).
/// </summary>
public class ScorecardCategory : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 200;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "ScorecardCategoryScorecardIdDisplayOrder", columnIndex: 0)]
    public Guid ScorecardId { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [Indexed(name: "ScorecardCategoryScorecardIdDisplayOrder", columnIndex: 1)]
    public int DisplayOrder { get; set; }

    public virtual Scorecard? Scorecard { get; set; }

    public virtual ICollection<ScorecardAttribute> Attributes { get; set; } = new List<ScorecardAttribute>();
}
