using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Interview.Utilities;

/// <summary>Shared participant-role validation (TIER0-CHUNK10-SPEC.md §0 Decision 3) — a panel
/// participant must hold Interviewer or HiringManager on the ticket's job. Extracted here so
/// InterviewSchedulingService.Create/Update and InterviewSlotOfferService.Create both call the
/// same JobRoleActor query logic rather than duplicating it (spec §6's own instruction).</summary>
public static class InterviewParticipantValidator
{
    private static readonly JobRoleConstants[] AllowedRoles = [JobRoleConstants.Interviewer, JobRoleConstants.HiringManager];

    /// <summary>Throws ArgumentException naming the first offending UserId that does not hold
    /// Interviewer or HiringManager on <paramref name="jobId"/> — reject, don't silently
    /// drop.</summary>
    public static async Task Validate(TenantDataContextType tenantContext, Guid jobId, IEnumerable<Guid> participantUserIds, string callerName)
    {
        var grantedUserIds = await tenantContext.JobRoleActor.AsNoTracking()
            .Where(x => x.JobId == jobId && AllowedRoles.Contains(x.JobRole))
            .Select(x => x.UserId)
            .Distinct()
            .ToListAsync();

        var grantedSet = grantedUserIds.ToHashSet();

        foreach (var userId in participantUserIds)
        {
            if (!grantedSet.Contains(userId))
                throw new ArgumentException($"{callerName}: user {userId} does not hold Interviewer or HiringManager on job {jobId} and cannot be a panel participant.");
        }
    }
}
