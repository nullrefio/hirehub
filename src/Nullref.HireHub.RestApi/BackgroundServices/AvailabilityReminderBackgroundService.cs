using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.RestApi.BackgroundServices;

/// <summary>
/// The daily availability reminder (MOBILE-APP-PLAN.md section 6.4): for every provisioned tenant it calls <see cref="IAvailabilityReminderService.SendStaleReminders"/>, which raises one "Is this still
/// right?" notification (pushed when the candidate has a device and push on) for each candidate whose availability was last confirmed 30 or more days ago. The Home card is computed live; this only adds the
/// nudge. The service is idempotent (each row records that its reminder was sent until the candidate saves or confirms again), so a tick that runs twice, a restart or a slow day never repeats one; this worker
/// only decides WHEN: it wakes every hour and runs once per UTC day, the first time it wakes at or after <see cref="RunHourUtc"/>. Same shape as <see cref="CredentialExpiryBackgroundService"/>
/// (singleton + scope factory, one scope per tenant with the tenant set first, one tenant's failure never stops the rest). RestApi only, exactly one instance (no distributed lock).
/// </summary>
public class AvailabilityReminderBackgroundService(IServiceScopeFactory scopeFactory, ILogger<AvailabilityReminderBackgroundService> logger) : BackgroundService
{
    public const int TickMinutes = 60;

    /// <summary>The UTC hour from which the day's run may start (15:00 UTC is mid-morning in the US, an hour or two after the credential reminders).</summary>
    public const int RunHourUtc = 15;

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
                    logger.LogError(ex, "AvailabilityReminderBackgroundService: a tick failed; trying again at the next one.");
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
            var sent = await scope.ServiceProvider.GetRequiredService<IAvailabilityReminderService>().SendStaleRemindersOn(utcNow);
            if (sent > 0)
                logger.LogInformation("AvailabilityReminderBackgroundService: tenant {TenantId}: {Reminders} reminder(s).", tenantId, sent);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "AvailabilityReminderBackgroundService: the reminder job failed for tenant {TenantId}; continuing.", tenantId);
        }
    }
}
