namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A credential type a job asks for (MOBILE-APP-PLAN.md sections 6.3 "Requirements per job" and 7.1): "RN licence" and "BLS" on a staff-nurse job. Candidates see a checklist of these on their
/// application, built from their wallet; recruiters see the same on the candidate card. <see cref="IsRequired"/> false means "nice to have": listed, but not counted in "N of M done".
/// At most one row per (job, type). Write only through IJobCredentialRequirementService.
/// </summary>
public class JobCredentialRequirement : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "JobCredentialRequirementJobIdCredentialTypeId", columnIndex: 0, isUnique: true)]
    public Guid JobId { get; set; }

    [Required]
    [Indexed(name: "JobCredentialRequirementJobIdCredentialTypeId", columnIndex: 1, isUnique: true)]
    public Guid CredentialTypeId { get; set; }

    [Required]
    public bool IsRequired { get; set; } = true;

    public virtual Job? Job { get; set; }

    public virtual CredentialType? CredentialType { get; set; }
}
