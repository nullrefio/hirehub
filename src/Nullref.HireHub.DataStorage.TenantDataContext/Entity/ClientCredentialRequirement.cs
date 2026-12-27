namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A credential type a client asks for before a clinician may start (Chunk 57c, AGENCY-WORKFLOW-PLAN.md): Mercy's own TB form, a hospital orientation. <see cref="FacilityId"/> null means every facility of the
/// client; set, it means that facility only. Readiness (CredentialReadinessEngine) adds these to the requirements of each job at the client's facilities; where the same type is also on the job, the job's row wins,
/// then the facility's, then the client's. <see cref="IsRequired"/> false means "nice to have": listed, never counted. At most one row per (client, facility or none, type): the unique index is declared in
/// ClientCredentialRequirementConfiguration with NULLS NOT DISTINCT so two client-wide rows of one type collide. Write only through IClientCredentialRequirementService.
/// </summary>
public class ClientCredentialRequirement : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    public Guid ClientId { get; set; }

    /// <summary>Null means the requirement applies to every facility of the client.</summary>
    public Guid? FacilityId { get; set; }

    [Required]
    public Guid CredentialTypeId { get; set; }

    [Required]
    public bool IsRequired { get; set; } = true;

    public virtual Client? Client { get; set; }

    public virtual Facility? Facility { get; set; }

    public virtual CredentialType? CredentialType { get; set; }
}
