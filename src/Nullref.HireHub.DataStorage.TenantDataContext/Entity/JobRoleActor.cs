using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One person holding one role on one Job — JIRA's project-role idea (TIER0-CHUNK2-SPEC.md).
/// A real delete, not append-only like TicketStageTransition: removing someone's access is
/// exactly that, a removal. Who granted/revoked what and when is the audit log's job (Chunk 3),
/// not this table's.
///
/// JobService.Create grants the creator a Recruiter row on their own job automatically — that's
/// how "owning recruiter" (FEATURES.md §3.6) is operationalised without a separate manual step.
/// Every other row here comes from the /jobs/{jobId}/actors endpoints (JobController), gated by
/// ManageJobs — there is no dedicated permission for managing actors (TIER0-CHUNK2-SPEC.md §0).
/// </summary>
public class JobRoleActor : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "JobRoleActorJobIdJobRoleUserId", columnIndex: 0, isUnique: true)]
    [Indexed(name: "JobRoleActorJobId", columnIndex: 0)]
    public Guid JobId { get; set; }

    [Required]
    [Indexed(name: "JobRoleActorJobIdJobRoleUserId", columnIndex: 1, isUnique: true)]
    public JobRoleConstants JobRole { get; set; }

    [Required]
    [Indexed(name: "JobRoleActorJobIdJobRoleUserId", columnIndex: 2, isUnique: true)]
    [Indexed(name: "JobRoleActorUserId", columnIndex: 0)]
    public Guid UserId { get; set; }

    public virtual Job? Job { get; set; }
}
