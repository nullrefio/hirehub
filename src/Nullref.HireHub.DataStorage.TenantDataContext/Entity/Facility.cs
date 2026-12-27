namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One site of a <see cref="Client"/> (Chunk 57a): the hospital or clinic a job is at and an assignment is worked at. <c>Job.FacilityId</c> and <c>Assignment.FacilityId</c> point here; the old free-text
/// <c>Facility</c> strings stay for one release (display fallback, mobile and Integration API contracts) and are written with this facility's <see cref="Name"/>. The name is unique within the client
/// (index declared in FacilityConfiguration). A facility with history is deactivated, never deleted. Write only through IClientService.
/// </summary>
public class Facility : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = Job.MaxLengthValues.Facility;
        public const int AddressLine1 = 200;
        public const int City = 100;
        public const int State = 2;
        public const int PostalCode = 20;
        public const int Phone = 50;
        public const int ExternalId = 100;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    public Guid ClientId { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(MaxLengthValues.AddressLine1)]
    public string? AddressLine1 { get; set; }

    [MaxLength(MaxLengthValues.City)]
    public string? City { get; set; }

    /// <summary>Two-letter US state code, upper case.</summary>
    [MaxLength(MaxLengthValues.State)]
    public string? State { get; set; }

    [MaxLength(MaxLengthValues.PostalCode)]
    public string? PostalCode { get; set; }

    /// <summary>Chunk 68a: ZIP centroid latitude, derived from <see cref="PostalCode"/> by ClientService on save (also when unchanged). Null when there is no ZIP or it is not a ZCTA; readers then fall back to an in-memory lookup of PostalCode (no backfill).</summary>
    public double? Latitude { get; set; }

    /// <summary>Chunk 68a: ZIP centroid longitude; see <see cref="Latitude"/>.</summary>
    public double? Longitude { get; set; }

    [MaxLength(MaxLengthValues.Phone)]
    public string? Phone { get; set; }

    [Required]
    public bool IsActive { get; set; } = true;

    /// <summary>The Integration API caller's own id for this facility (<c>facilityExternalId</c> on a pushed job).</summary>
    [MaxLength(MaxLengthValues.ExternalId)]
    public string? ExternalId { get; set; }

    public virtual Client? Client { get; set; }
}
