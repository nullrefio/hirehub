using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Services;

public interface IClearToStartService
{
    /// <summary>"Which starts are not clear, and what GP is at stake?" (Chunk 64b): the scheduled assignments (no stored status) that start after today and no later than today plus <paramref name="days"/> (1 to 60, 14 by default;
    /// 422 <c>invalid_days</c>) whose job requires at least one credential that is not ready for the whole assignment, soonest start first, at most 200 rows then <c>truncated</c>. Only tickets the caller may see are used (a
    /// confidential job is never listed to someone who cannot see it). The GP is filled only for a caller with ViewRates tenant-wide. The caller must hold ViewCandidates (the controller's gate).</summary>
    [QueryMethod]
    Task<ClearToStartModel> List(int days = ClearToStartRules.DefaultDays);
}

/// <summary>
/// Chunk 64b (DATA-INSIGHTS-CHUNK64-SPEC.md): the endpoint over <see cref="ClearToStartQueries"/>, the same query the "Not clear to start" queue and the My Desk tile read. Visibility is the ending-soon rule
/// (<see cref="TicketVisibility"/>); money follows ViewRates tenant-wide.
/// </summary>
[ScopedLifetime]
public class ClearToStartService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService)
    : ServiceBase(serviceConfiguration), IClearToStartService
{
    /// <summary>"Today" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateOnly Today() => AssignmentRules.TodayUtc();

    public async Task<ClearToStartModel> List(int days = ClearToStartRules.DefaultDays)
    {
        days = ClearToStartRules.ValidateDays(days);
        var userId = UserContextService.UserId;
        var today = Today();
        var includeMoney = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewRates);

        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
        var items = await ClearToStartQueries.Load(TenantContext, visibility.Apply(TenantContext.Ticket.AsNoTracking()), today, days, includeMoney);

        var model = new ClearToStartModel { Today = today, Days = days, RatesHidden = !includeMoney, Truncated = items.Count > ClearToStartRules.MaxRows };
        if (includeMoney && items.Any(x => x.GpOverAssignment != null))
            model.TotalGpAtRisk = items.Sum(x => x.GpOverAssignment ?? 0m);

        model.Items = items.Take(ClearToStartRules.MaxRows).ToList();
        return model;
    }
}
