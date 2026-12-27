using Nullref.HireHub.Services.Core.Features.Referral.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.RestApi.BackgroundServices;

/// <summary>
/// The referral sweep (MOBILE-APP-PLAN.md section 11 phase 3): for every provisioned tenant it calls <see cref="IReferralTrackingService.Reconcile"/>, which marks an Applied referral Hired once its application reached a
/// Hired-kind stage (the referrer gets one "Your referral was hired" notification) and expires links nobody used for 90 days. The sweep is idempotent (a row that already moved on is never touched or announced again), so unlike
/// the daily workers this one simply runs on every tick, every <see cref="TickMinutes"/> minutes, and a restart or a second run changes nothing. Hired is found here rather than hooked into each place a ticket can move, so every
/// move path (staff, automation, bulk) is covered. Same shape as <see cref="JobMatchDigestBackgroundService"/> (singleton + scope factory, one scope per tenant with the tenant set first, one tenant's failure never stops the
/// rest). RestApi only, exactly one instance (no distributed lock).
/// </summary>
public class ReferralBackgroundService(IServiceScopeFactory scopeFactory, ILogger<ReferralBackgroundService> logger) : BackgroundService
{
    public const int TickMinutes = 30;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(TickMinutes));
        try
        {
            do
            {
                try
                {
                    await RunOnce(DateTime.UtcNow, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A tick that cannot even list the tenants (database down) must not stop the host: BackgroundService exceptions end the process.
                    logger.LogError(ex, "ReferralBackgroundService: a tick failed; trying again at the next one.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    /// <summary>One full pass over every provisioned tenant.</summary>
    internal async Task RunOnce(DateTime utcNow, CancellationToken cancellationToken)
    {
        List<Guid> tenantIds;
        using (var adminScope = scopeFactory.CreateScope())
        {
            var adminContext = adminScope.ServiceProvider.GetRequiredService<AdminDataContextType>();
            tenantIds = await adminContext.Tenant.AsNoTracking()
                .Where(x => x.IsCreated && !x.HasCreationError)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
        }

        foreach (var tenantId in tenantIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await RunTenant(tenantId, utcNow);
        }
    }

    internal async Task RunTenant(Guid tenantId, DateTime utcNow)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            scope.ServiceProvider.GetRequiredService<IUserContextService>().TenantId = tenantId;
            var changed = await scope.ServiceProvider.GetRequiredService<IReferralTrackingService>().Reconcile(utcNow);
            if (changed > 0)
                logger.LogInformation("ReferralBackgroundService: tenant {TenantId}: {Changes} referral(s) updated.", tenantId, changed);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "ReferralBackgroundService: the sweep failed for tenant {TenantId}; continuing.", tenantId);
        }
    }
}
