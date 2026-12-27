using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A staffing client (Chunk 57a, AGENCY-WORKFLOW-PLAN.md): the health system, hospital, clinic or managed service provider the agency places clinicians with. A client owns facilities
/// (<see cref="Facility"/>) and business contacts (<see cref="ClientContact"/>); a job and an assignment point at a facility. A client with history is deactivated (<see cref="IsActive"/>), never
/// deleted. The name is unique per tenant in practice (the service refuses a second one with 409 <c>client_name_taken</c>; the tenant-wide case-insensitive collation makes the comparison
/// case-insensitive). <see cref="ExternalId"/> and <see cref="IntegrationClientId"/> are for the Integration API: a client auto-created from a job board's facility name has neither.
/// Write only through IClientService.
/// </summary>
public class Client : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 200;
        public const int Website = 300;
        public const int Phone = 50;
        public const int Notes = 2000;
        public const int ExternalId = 100;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public ClientKindConstants Kind { get; set; } = ClientKindConstants.Other;

    [MaxLength(MaxLengthValues.Website)]
    public string? Website { get; set; }

    [MaxLength(MaxLengthValues.Phone)]
    public string? Phone { get; set; }

    [MaxLength(MaxLengthValues.Notes)]
    public string? Notes { get; set; }

    [Required]
    public bool IsActive { get; set; } = true;

    /// <summary>The Integration API caller's own id for this client, when it supplied one.</summary>
    [MaxLength(MaxLengthValues.ExternalId)]
    public string? ExternalId { get; set; }

    /// <summary>The integration client (job board) that created this account, when one did.</summary>
    public Guid? IntegrationClientId { get; set; }

    public virtual IntegrationClient? IntegrationClient { get; set; }

    public virtual List<Facility> Facilities { get; set; } = [];

    public virtual List<ClientContact> Contacts { get; set; } = [];
}
