using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.RestApi.BackgroundServices;

/// <summary>
/// The daily credential-expiry job (MOBILE-APP-PLAN.md section 6.3): for every provisioned tenant it calls <see cref="ICredentialExpiryService.SendDueReminders"/>, which reminds candidates (push, plus email when push is
/// not available) as the days left reach their credential type's schedule (default 60/30/14/7/0) and gives the recruiters of the candidates' open applications one digest push; the Today feed's "credentials
/// expiring" card is computed live from the same data. The service is idempotent (each credential records the reminder threshold last sent), so a tick that runs twice, a restart or a slow day never repeats a
/// reminder; this worker only decides WHEN: it wakes every hour and runs once per UTC day, the first time it wakes at or after <see cref="RunHourUtc"/> (morning in the US, so a push lands in waking hours).
/// Same shape as the other workers (singleton + scope factory, one scope per tenant with the tenant set first, one tenant's failure never stops the rest). RestApi only, exactly one instance (no distributed lock).
/// </summary>
public class CredentialExpiryBackgroundService(IServiceScopeFactory scopeFactory, ILogger<CredentialExpiryBackgroundService> logger) : BackgroundService
{
    public const int TickMinutes = 60;

    /// <summary>The UTC hour from which the day's run may start (13:00 UTC is 8-9 am in the US Central/Eastern zones).</summary>
    public const int RunHourUtc = 13;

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
                    logger.LogError(ex, "CredentialExpiryBackgroundService: a tick failed; trying again at the next one.");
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

        await RunOnce(day, cancellationToken);
        _lastRunDay = day;
        return true;
    }

    /// <summary>One full pass over every provisioned tenant.</summary>
    internal async Task RunOnce(DateOnly today, CancellationToken cancellationToken)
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
            await RunTenant(tenantId, today);
        }
    }

    internal async Task RunTenant(Guid tenantId, DateOnly today)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            scope.ServiceProvider.GetRequiredService<IUserContextService>().TenantId = tenantId;
            var run = await scope.ServiceProvider.GetRequiredService<ICredentialExpiryService>().SendDueRemindersOn(today);
            if (run.RemindersSent > 0)
                logger.LogInformation("CredentialExpiryBackgroundService: tenant {TenantId}: {Reminders} reminder(s), {Emails} email(s), {Digests} recruiter digest(s).", tenantId, run.RemindersSent, run.EmailsSent, run.RecruiterDigests);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "CredentialExpiryBackgroundService: the expiry job failed for tenant {TenantId}; continuing.", tenantId);
        }
    }
}
