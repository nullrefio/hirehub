namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A Job's scorecard definition — at most one per Job (TIER0-CHUNK11-SPEC.md §0 Decision 1),
/// schema-enforced via a unique index on JobId, not only a service-layer check. Attaches
/// directly to Job rather than routing through a JobKickoff object (Decision 2, out of scope).
/// </summary>
public class Scorecard : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 200;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(isUnique: true)]
    public Guid JobId { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    public virtual Job? Job { get; set; }

    public virtual ICollection<ScorecardCategory> Categories { get; set; } = new List<ScorecardCategory>();
}
