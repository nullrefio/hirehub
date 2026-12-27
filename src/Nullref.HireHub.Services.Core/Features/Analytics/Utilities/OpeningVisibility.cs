using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>
/// Which openings a caller may see in a report (the 52f/55c/55d rule, Chunk 68d: extracted from <c>AnalyticsService.VisibleOpenings</c> so the wallboard shares it): approved-and-opened openings (<c>OpenedAt</c> set), minus those of a confidential job
/// the caller may not see (<c>ViewConfidentialJobs</c> tenant-wide, or a role on the job). <see cref="NonConfidential"/> is the kiosk's: no user, so every confidential job is left out (the 63e rule).
/// </summary>
public static class OpeningVisibility
{
    public static async Task<IQueryable<TenantEntity.Opening>> Apply(TenantDataContextType context, IJobAuthorizationService jobAuthorizationService, Guid userId)
    {
        var openings = context.Opening.AsNoTracking().Where(x => x.OpenedAt != null);
        if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs))
        {
            var grantedJobIds = await jobAuthorizationService.GetJobIdsWithActorGrant(userId);
            openings = openings.Where(x => !x.Job!.IsConfidential || grantedJobIds.Contains(x.JobId));
        }

        return openings;
    }

    public static IQueryable<TenantEntity.Opening> NonConfidential(TenantDataContextType context)
        => context.Opening.AsNoTracking().Where(x => x.OpenedAt != null && !x.Job!.IsConfidential);
}
