using System.Collections.Concurrent;
using Nullref.HireHub.Hosting.Push;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.RestApi.BackgroundServices;

/// <summary>
/// The push outbox worker (MOBILE-APP-PLAN.md section 7.3): every <see cref="IntervalSeconds"/> seconds it walks the provisioned tenants, takes their <c>Pending</c>
/// notifications (oldest first, at most <see cref="BatchSize"/> per tenant and tick) and sends each to the party's active devices through <see cref="IPushSender"/>.
/// Per notification:
/// <list type="bullet">
/// <item>push switched off for the type: Skipped. Older than <see cref="StaleAfter"/> (the worker was down) or already read in the inbox: Skipped, the inbox still has it.</item>
/// <item>no active device with a token: Skipped. Devices in the party's quiet hours for the type (compared in the device's own time zone) are left out; none left: Skipped.</item>
/// <item>the payload is the generic title and body plus a data block of exactly <c>type</c>, <c>route</c> and <c>tenantSlug</c> (no personal data), and the party's unread notification count as the APNs badge.</item>
/// <item>any device accepted it: Sent. An unregistered or invalid token deactivates that device. A temporary failure counts an attempt and retries after a backoff of
/// <see cref="Backoff"/> (15 s, then 1 min); the third failed attempt marks it Failed. A permanent refusal is Failed at once.</item>
/// </list>
/// The retry delay is kept in memory (a restart retries at once); the attempt count is the row's PushAttempts. Same shape as the other workers: a singleton taking only
/// <see cref="IServiceScopeFactory"/>, one fresh scope per tenant with the tenant set first, one tenant's failure never stops the others. RestApi only (the MobileApi never
/// sends), and with no distributed lock it must run in exactly one host.
/// </summary>
public class PushDispatchBackgroundService(
    IServiceScopeFactory scopeFactory,
    IPushSender sender,
    ILogger<PushDispatchBackgroundService> logger)
    : BackgroundService
{
    public const int IntervalSeconds = 5;
    public const int BatchSize = 100;
    public const int MaxAttempts = 3;
    public static readonly TimeSpan StaleAfter = TimeSpan.FromHours(2);

    /// <summary>Wait before attempt 2 and attempt 3.</summary>
    public static readonly TimeSpan[] Backoff = [TimeSpan.FromSeconds(15), TimeSpan.FromMinutes(1)];

    private readonly ConcurrentDictionary<Guid, DateTime> _retryNotBefore = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(IntervalSeconds));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await DispatchOnce(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A tick that cannot even list the tenants (database down) must not stop the host: BackgroundService exceptions end the process.
                    logger.LogError(ex, "PushDispatchBackgroundService: a tick failed; trying again at the next one.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }

    /// <summary>One full tick over every provisioned tenant; <c>internal</c> so tests can drive it without the timer.</summary>
    internal async Task DispatchOnce(CancellationToken cancellationToken)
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
            try
            {
                await DispatchTenant(tenantId, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "PushDispatchBackgroundService: unexpected failure for tenant {TenantId}; continuing with the remaining tenants.", tenantId);
            }
        }
    }

    internal async Task DispatchTenant(Guid tenantId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        scope.ServiceProvider.GetRequiredService<IUserContextService>().TenantId = tenantId;
        var context = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();

        var now = DateTime.UtcNow;
        var pending = await context.Notification
            .Where(x => x.PushStatus == NotificationPushStatusConstants.Pending)
            .OrderBy(x => x.CreatedAt)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var notification in pending)
        {
            if (_retryNotBefore.TryGetValue(notification.Id, out var notBefore) && notBefore > now)
                continue;

            try
            {
                await Dispatch(context, notification, now, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "PushDispatchBackgroundService: notification {NotificationId} of tenant {TenantId} failed; it stays pending.", notification.Id, tenantId);
                context.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>Forgets every pending retry delay so a test can run the next attempt at once.</summary>
    internal void ResetBackoff() => _retryNotBefore.Clear();

    private async Task Dispatch(TenantDataContextType context, TenantEntity.Notification notification, DateTime now, CancellationToken cancellationToken)
    {
        // Stale (the worker was down) or already read in the inbox: the row stays in the inbox, a push would only be noise.
        if (now - notification.CreatedAt > StaleAfter || notification.ReadAt != null)
        {
            await Finish(context, notification, NotificationPushStatusConstants.Skipped, now);
            return;
        }

        var preference = await context.NotificationPreference.AsNoTracking()
            .FirstOrDefaultAsync(x => x.PartyId == notification.PartyId && x.Type == notification.Type, cancellationToken);
        if (preference is { PushEnabled: false })
        {
            await Finish(context, notification, NotificationPushStatusConstants.Skipped, now);
            return;
        }

        var devices = await context.DeviceRegistration
            .Where(x => x.PartyId == notification.PartyId && x.IsActive && x.PushToken != null && x.PushToken != "")
            .ToListAsync(cancellationToken);
        var reachable = devices.Where(x => !InQuietHours(preference, x.TimeZone, now)).ToList();
        if (reachable.Count == 0)
        {
            await Finish(context, notification, NotificationPushStatusConstants.Skipped, now);
            return;
        }

        var badge = await context.Notification.AsNoTracking()
            .CountAsync(x => x.PartyId == notification.PartyId && x.ReadAt == null, cancellationToken);
        var data = BuildData(notification);

        var accepted = false;
        var transient = false;
        var invalidated = 0;
        foreach (var device in reachable)
        {
            var outcome = await sender.Send(new PushMessage(device.PushToken!, notification.Title, notification.Body, data, badge), cancellationToken);
            switch (outcome)
            {
                case PushSendOutcome.Sent:
                    accepted = true;
                    break;
                case PushSendOutcome.InvalidToken:
                    device.IsActive = false;
                    invalidated++;
                    break;
                case PushSendOutcome.TransientFailure:
                    transient = true;
                    break;
            }
        }

        notification.PushAttempts++;
        if (accepted)
        {
            _retryNotBefore.TryRemove(notification.Id, out _);
            notification.PushStatus = NotificationPushStatusConstants.Sent;
            notification.PushedAt = now;
        }
        else if (transient && notification.PushAttempts < MaxAttempts)
        {
            _retryNotBefore[notification.Id] = now + Backoff[Math.Min(notification.PushAttempts - 1, Backoff.Length - 1)];
        }
        else
        {
            _retryNotBefore.TryRemove(notification.Id, out _);
            // Every reachable device turned out to have a dead token: nobody to push to, which is a skip, not a failure.
            notification.PushStatus = !transient && invalidated == reachable.Count
                ? NotificationPushStatusConstants.Skipped
                : NotificationPushStatusConstants.Failed;
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    private static async Task Finish(TenantDataContextType context, TenantEntity.Notification notification, NotificationPushStatusConstants status, DateTime now)
    {
        notification.PushStatus = status;
        await context.SaveChangesAsync();
    }

    /// <summary>The data block of a push: the three keys the app needs to open the thing, nothing else (details load after sign-in, so no ids of people, no text).</summary>
    internal static Dictionary<string, string> BuildData(TenantEntity.Notification notification)
    {
        var data = new Dictionary<string, string>();
        foreach (var key in new[] { "type", "route", "tenantSlug" })
        {
            if (notification.DataJson.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value))
                data[key] = value;
        }

        return data;
    }

    /// <summary>True when the device's local time (its IANA time zone, UTC when unknown) is inside the preference's quiet-hours window; a window that ends before it starts wraps past midnight.</summary>
    internal static bool InQuietHours(TenantEntity.NotificationPreference? preference, string? timeZone, DateTime utcNow)
    {
        if (preference?.QuietHoursStart == null || preference.QuietHoursEnd == null)
            return false;

        var local = TimeOnly.FromDateTime(ToLocal(timeZone, utcNow));
        var start = preference.QuietHoursStart.Value;
        var end = preference.QuietHoursEnd.Value;
        if (start == end)
            return false;

        return start < end ? local >= start && local < end : local >= start || local < end;
    }

    private static DateTime ToLocal(string? timeZone, DateTime utcNow)
    {
        if (!string.IsNullOrWhiteSpace(timeZone))
        {
            try
            {
                return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), TimeZoneInfo.FindSystemTimeZoneById(timeZone));
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                // An unknown zone id: fall back to UTC.
            }
        }

        return utcNow;
    }
}
