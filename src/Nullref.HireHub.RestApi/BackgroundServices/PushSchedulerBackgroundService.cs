using Nullref.HireHub.Services.Core.Features.Message.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.RestApi.BackgroundServices;

/// <summary>
/// The time-driven half of the mobile notifications (MOBILE-APP-PLAN.md sections 5.4, 6.5 and 7.4), once a minute per tenant:
/// <see cref="IScheduledPushService.PublishInterviewNotifications"/> writes InterviewSoon (staff on the interview, 30 minutes before) and InterviewReminder (the
/// candidate, 24 hours and 1 hour before) notification rows, which <see cref="PushDispatchBackgroundService"/> then pushes; and
/// <see cref="IHeldMessageEmailService.SendDue"/> sends the "new message" emails held back for candidates who have the app, if the message is still unread after 15 minutes.
/// Both are idempotent, so a slow tick or a restart never duplicates anything. Same shape as the other workers (singleton + scope factory, one scope per tenant with the tenant
/// set first, a tenant's failure never stops the rest). RestApi only, exactly one instance (no distributed lock).
/// </summary>
public class PushSchedulerBackgroundService(IServiceScopeFactory scopeFactory, ILogger<PushSchedulerBackgroundService> logger) : BackgroundService
{
    public const int IntervalSeconds = 60;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(IntervalSeconds));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await RunOnce(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A tick that cannot even list the tenants (database down) must not stop the host: BackgroundService exceptions end the process.
                    logger.LogError(ex, "PushSchedulerBackgroundService: a tick failed; trying again at the next one.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    /// <summary>One full tick over every provisioned tenant; <c>internal</c> so tests can drive it without the timer.</summary>
    internal async Task RunOnce(CancellationToken cancellationToken)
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
            await RunTenant(tenantId);
        }
    }

    internal async Task RunTenant(Guid tenantId)
    {
        // Two separate scopes: a failure (and the tracked state it leaves behind) in one step must not touch the other.
        await Step(tenantId, "interview notifications", s => s.GetRequiredService<IScheduledPushService>().PublishInterviewNotifications());
        await Step(tenantId, "held message emails", s => s.GetRequiredService<IHeldMessageEmailService>().SendDue());
    }

    private async Task Step(Guid tenantId, string name, Func<IServiceProvider, Task> work)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            scope.ServiceProvider.GetRequiredService<IUserContextService>().TenantId = tenantId;
            await work(scope.ServiceProvider);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "PushSchedulerBackgroundService: {Step} failed for tenant {TenantId}; continuing.", name, tenantId);
        }
    }
}
