using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A business contact at a <see cref="Client"/> (Chunk 57a), optionally tied to one of its facilities: the nurse manager to call about a stalled submittal, the credentialing office to chase. These are
/// business contacts, not candidates: they never appear in candidate search, candidate counts or candidate retention purges. A contact who left is deactivated. Write only through IClientService.
/// </summary>
public class ClientContact : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 100;
        public const int Title = 150;
        public const int Email = 254;
        public const int Phone = 50;
        public const int Notes = 1000;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    public Guid ClientId { get; set; }

    /// <summary>Null means the contact belongs to the client as a whole.</summary>
    public Guid? FacilityId { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string LastName { get; set; } = string.Empty;

    [MaxLength(MaxLengthValues.Title)]
    public string? Title { get; set; }

    [MaxLength(MaxLengthValues.Email)]
    public string? Email { get; set; }

    [MaxLength(MaxLengthValues.Phone)]
    public string? Phone { get; set; }

    [Required]
    public ClientContactRoleConstants Role { get; set; } = ClientContactRoleConstants.Other;

    /// <summary>At most one primary contact per client (or per facility, for a facility contact); the service demotes the previous one.</summary>
    [Required]
    public bool IsPrimary { get; set; }

    [Required]
    public bool IsActive { get; set; } = true;

    /// <summary>When the contact was retired (IsActive switched off); null while active, and null on a row retired before this column existed (RetentionPurgeService then falls back to ModifiedTimestamp). Set and cleared only by IClientService. It is the anchor of the retired-contact retention sweep, which is why it is not ModifiedTimestamp: editing a retired contact's notes must not restart the clock.</summary>
    public DateTime? RetiredAt { get; set; }

    [MaxLength(MaxLengthValues.Notes)]
    public string? Notes { get; set; }

    public virtual Client? Client { get; set; }

    public virtual Facility? Facility { get; set; }
}
