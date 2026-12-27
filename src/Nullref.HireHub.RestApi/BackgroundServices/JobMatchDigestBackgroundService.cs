using Nullref.HireHub.Services.Core.Features.JobMatch.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.RestApi.BackgroundServices;

/// <summary>
/// The weekly job-match digest (MOBILE-APP-PLAN.md section 6.5): for every provisioned tenant it calls <see cref="IJobMatchDigestService.SendDigests"/>, which raises one "New jobs that match you" notification (pushed when the
/// candidate has a device and push on) for each candidate with new fitting jobs who did not get one in the last 6.5 days. The service is idempotent and decides who is due (the notification rows record who was told and when),
/// so this worker only decides WHEN: it wakes every hour and runs once per UTC day, the first time it wakes at or after <see cref="RunHourUtc"/>; "weekly" is the service's rule, not the schedule's. Same shape as
/// <see cref="AvailabilityReminderBackgroundService"/> (singleton + scope factory, one scope per tenant with the tenant set first, one tenant's failure never stops the rest). RestApi only, exactly one instance (no distributed lock).
/// </summary>
public class JobMatchDigestBackgroundService(IServiceScopeFactory scopeFactory, ILogger<JobMatchDigestBackgroundService> logger) : BackgroundService
{
    public const int TickMinutes = 60;

    /// <summary>The UTC hour from which the day's run may start (16:00 UTC is late morning in the US, after the credential and availability reminders).</summary>
    public const int RunHourUtc = 16;

    private DateOnly? _lastRunDay;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(TickMinutes));
        try
        {
            do
            {
                try
                {
                    await Tick(DateTime.UtcNow, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A tick that cannot even list the tenants (database down) must not stop the host: BackgroundService exceptions end the process.
                    logger.LogError(ex, "JobMatchDigestBackgroundService: a tick failed; trying again at the next one.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    /// <summary>One wake-up: runs the daily job when it is due (<c>internal</c> so tests can drive it with a clock). Returns whether it ran.</summary>
    internal async Task<bool> Tick(DateTime utcNow, CancellationToken cancellationToken)
    {
        var day = DateOnly.FromDateTime(utcNow);
        if (utcNow.Hour < RunHourUtc || _lastRunDay == day)
            return false;

        await RunOnce(utcNow, cancellationToken);
        _lastRunDay = day;
        return true;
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
            var sent = await scope.ServiceProvider.GetRequiredService<IJobMatchDigestService>().SendDigestsOn(utcNow);
            if (sent > 0)
                logger.LogInformation("JobMatchDigestBackgroundService: tenant {TenantId}: {Digests} digest(s).", tenantId, sent);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "JobMatchDigestBackgroundService: the digest job failed for tenant {TenantId}; continuing.", tenantId);
        }
    }
}
