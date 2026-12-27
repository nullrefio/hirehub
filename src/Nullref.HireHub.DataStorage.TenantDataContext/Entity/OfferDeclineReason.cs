namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A plain tenant catalog of offer-decline reasons — no StageKind restriction the way Chunk 9's
/// OutcomeReason has one, since a decline reason's domain is offers, not pipeline stages
/// (TIER0-CHUNK11B-SPEC.md §4).
/// </summary>
public class OfferDeclineReason : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 200;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    [Indexed(isUnique: true)]
    public string Name { get; set; } = string.Empty;
}
