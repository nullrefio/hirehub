using Nullref.HireHub.Services.Core.Features.UserAccount.Services;

namespace Nullref.HireHub.Services.Core.Features.Authorization.Services;

/// <summary>Which kind of resource a route id refers to, for resolving it to a Job — used by
/// HasResourcePermission and RestApi's [HasJobPermission] filter (TIER0-CHUNK2-SPEC.md §4/§6).
/// A Ticket resolves to its Job via Ticket.JobId; JobRoleActor is scoped to Job only, this chunk
/// (TIER0-CHUNK2-SPEC.md §0 — "where grants attach").</summary>
public enum JobResourceKind
{
    Job,
    Ticket,
}

/// <summary>
/// Resource-scoped authorization (TIER0-CHUNK2-SPEC.md). The single place this logic lives —
/// RestApi's CheckJobPermissionFilter/CheckJobListPermissionFilter and the JobService/
/// TicketService confidentiality checks all call through here rather than duplicating it.
///
/// The rule everything below implements is additive, never subtractive (spec §0): a caller who
/// already holds a permission tenant-wide (via Role.Permissions) keeps seeing everything for it,
/// unchanged. A JobRoleActor grant exists only to extend access to someone who does NOT hold the
/// tenant-wide permission, scoped to the specific job(s) they're actually on.
///
/// Confidentiality (Job.IsConfidential/CustomField.IsConfidential) is a separate, layered-on-top
/// concern — HasJobPermission/HasResourcePermission say nothing about it. A caller who passes
/// HasResourcePermission(..., ViewCandidates) can still be denied a confidential job unless they
/// separately pass CanViewConfidentialJob. JobService/TicketService check both.
/// </summary>
public interface IJobAuthorizationService
{
    /// <summary>True if the caller holds <paramref name="permission"/> tenant-wide, via
    /// Role.Permissions — the same resolution CheckPermissionFilter already uses, exposed here
    /// so callers that need both the fast tenant-wide check and the job-scoped fallback (or just
    /// the tenant-wide check, e.g. for confidentiality) don't need a second dependency on
    /// IUserAccountService.</summary>
    Task<bool> HasTenantWidePermission(Guid userId, PermissionConstants permission);

    /// <summary>True if the caller can exercise <paramref name="permission"/> on this specific
    /// job — tenant-wide (fast path, one query) OR via a JobRoleActor row on this job whose role
    /// implies the permission (TIER0-CHUNK2-SPEC.md §5's hardcoded map). Says nothing about
    /// confidentiality — see CanViewConfidentialJob.</summary>
    Task<bool> HasJobPermission(Guid userId, Guid jobId, PermissionConstants permission);

    /// <summary>Same as HasJobPermission, but for a route id that might name a Job or a Ticket —
    /// resolves a Ticket to its Job first. Additionally grants ViewCandidates (only) when the
    /// resource is a Ticket the caller is AssignedToUserId on, even with zero JobRoleActor rows
    /// (the "assigned interviewer sees their own ticket" relationship grant, FEATURES.md §3.6).
    /// Returns false if the resource doesn't exist — this is an authorization check, not a
    /// lookup; callers still 404 through their own not-found handling afterward.</summary>
    Task<bool> HasResourcePermission(Guid userId, Guid resourceId, JobResourceKind resourceKind, PermissionConstants permission);

    /// <summary>Every JobId the caller can exercise <paramref name="permission"/> on via a
    /// JobRoleActor grant (job-scoped only — does NOT include jobs visible only through a
    /// tenant-wide permission; a caller with the tenant-wide permission doesn't need this list,
    /// they see everything). The job-scoped list-filter for TicketService.List/ListBoard.</summary>
    Task<List<Guid>> GetAccessibleJobIds(Guid userId, PermissionConstants permission);

    /// <summary>True if the caller may see a job marked IsConfidential = true: either
    /// ViewConfidentialJobs tenant-wide, or ANY JobRoleActor row on that job (any role — holding
    /// a grant on a confidential job at all is what makes it visible, not which specific
    /// permission that grant implies).</summary>
    Task<bool> CanViewConfidentialJob(Guid userId, Guid jobId);

    /// <summary>Every JobId the caller holds any JobRoleActor row on, regardless of role or
    /// permission — used by JobService.List to decide which confidential jobs a job-scoped-only
    /// caller may still see alongside the non-confidential ones.</summary>
    Task<HashSet<Guid>> GetJobIdsWithActorGrant(Guid userId);
}

[ScopedLifetime]
public class JobAuthorizationService(IServiceConfiguration serviceConfiguration, IUserAccountService userAccountService)
    : ServiceBase(serviceConfiguration), IJobAuthorizationService
{
    /// <summary>JobRoleConstants -> the PermissionConstants it implies on that one job. Hardcoded
    /// and tenant-invariant (TIER0-CHUNK2-SPEC.md §0/§5) — unlike Role.Permissions, a tenant
    /// cannot edit what an Interviewer can do on a job. Interviewer/Approver/Observer currently
    /// resolve to the identical read-only set; kept as distinct enum members because FEATURES.md
    /// §3.6 names them separately and Chunk 11 will differentiate them (Interviewers submit
    /// scorecards, Observers never do, Approvers get an actual approval permission).</summary>
    private static readonly Dictionary<JobRoleConstants, PermissionConstants[]> ImpliedPermissions = new()
    {
        [JobRoleConstants.HiringManager] =
        [
            PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard,
            PermissionConstants.MoveTicketStage, PermissionConstants.AssignTickets, PermissionConstants.ManageJobs,
        ],
        [JobRoleConstants.Recruiter] =
        [
            PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates, PermissionConstants.ViewKanbanBoard,
            PermissionConstants.MoveTicketStage, PermissionConstants.AssignTickets, PermissionConstants.ManageJobs,
        ],
        [JobRoleConstants.Coordinator] =
        [
            PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.AssignTickets,
        ],
        [JobRoleConstants.Interviewer] = [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard],
        [JobRoleConstants.Approver] = [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard],
        [JobRoleConstants.Observer] = [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard],
    };

    public async Task<bool> HasTenantWidePermission(Guid userId, PermissionConstants permission)
    {
        var effective = await userAccountService.GetEffectivePermissions(userId);
        return effective.Contains(permission);
    }

    public async Task<bool> HasJobPermission(Guid userId, Guid jobId, PermissionConstants permission)
    {
        if (await HasTenantWidePermission(userId, permission))
            return true;

        var roles = await TenantContext.JobRoleActor.AsNoTracking()
            .Where(x => x.JobId == jobId && x.UserId == userId)
            .Select(x => x.JobRole)
            .ToListAsync();

        return roles.Any(role => ImpliedPermissions.TryGetValue(role, out var implied) && implied.Contains(permission));
    }

    public async Task<bool> HasResourcePermission(Guid userId, Guid resourceId, JobResourceKind resourceKind, PermissionConstants permission)
    {
        Guid jobId;
        Guid? assignedToUserId = null;

        if (resourceKind == JobResourceKind.Job)
        {
            jobId = resourceId;
        }
        else
        {
            var ticket = await TenantContext.Ticket.AsNoTracking()
                .Where(x => x.Id == resourceId)
                .Select(x => new { x.JobId, x.AssignedToUserId })
                .FirstOrDefaultAsync();

            if (ticket == null)
                return false;

            jobId = ticket.JobId;
            assignedToUserId = ticket.AssignedToUserId;
        }

        if (await HasJobPermission(userId, jobId, permission))
            return true;

        return permission == PermissionConstants.ViewCandidates && assignedToUserId == userId;
    }

    public async Task<List<Guid>> GetAccessibleJobIds(Guid userId, PermissionConstants permission)
    {
        var grants = await TenantContext.JobRoleActor.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new { x.JobId, x.JobRole })
            .ToListAsync();

        return grants
            .Where(x => ImpliedPermissions.TryGetValue(x.JobRole, out var implied) && implied.Contains(permission))
            .Select(x => x.JobId)
            .Distinct()
            .ToList();
    }

    public async Task<bool> CanViewConfidentialJob(Guid userId, Guid jobId)
    {
        if (await HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs))
            return true;

        return await TenantContext.JobRoleActor.AsNoTracking().AnyAsync(x => x.JobId == jobId && x.UserId == userId);
    }

    public async Task<HashSet<Guid>> GetJobIdsWithActorGrant(Guid userId)
    {
        var jobIds = await TenantContext.JobRoleActor.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => x.JobId)
            .Distinct()
            .ToListAsync();

        return jobIds.ToHashSet();
    }
}
