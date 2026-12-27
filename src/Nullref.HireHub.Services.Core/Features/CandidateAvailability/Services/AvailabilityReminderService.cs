using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;
using Nullref.HireHub.Services.Core.Features.Notification.Services;

namespace Nullref.HireHub.Services.Core.Features.CandidateAvailability.Services;

public interface IAvailabilityReminderService
{
    /// <summary>The daily "Is this still right?" job for the ambient tenant (MOBILE-APP-PLAN.md section 6.4): every candidate whose availability was last confirmed
    /// <see cref="AvailabilityRules.StaleAfterDays"/> or more days ago gets one AvailabilityCheck notification (a push when they have a device and push on). Idempotent: the row records that the
    /// reminder was sent (<c>StaleReminderSentAt</c>, cleared by a save or "Still accurate"), so a repeat run, a second run in a day or a restart sends nothing new. Returns how many were sent.
    /// Not exposed as a command.</summary>
    Task<int> SendStaleReminders();

    /// <summary>The same with "now" passed in, so the clock is testable.</summary>
    Task<int> SendStaleRemindersOn(DateTime nowUtc);
}

/// <summary>The work behind RestApi's <c>AvailabilityReminderBackgroundService</c>. One reminder per confirmation: the in-app Home card keeps asking after that, but the phone is not buzzed again until the
/// candidate has confirmed once more and let another 30 days pass. The copy is generic (no dates, no states).</summary>
[ScopedLifetime]
public class AvailabilityReminderService(IServiceConfiguration serviceConfiguration, INotificationEvents notificationEvents)
    : ServiceBase(serviceConfiguration), IAvailabilityReminderService
{
    private const int MaxPerRun = 500;

    public Task<int> SendStaleReminders() => SendStaleRemindersOn(DateTime.UtcNow);

    public async Task<int> SendStaleRemindersOn(DateTime nowUtc)
    {
        var cutoff = nowUtc.AddDays(-AvailabilityRules.StaleAfterDays);
        var due = await TenantContext.CandidateAvailability
            .Where(x => x.ConfirmedAt <= cutoff && x.StaleReminderSentAt == null)
            .OrderBy(x => x.ConfirmedAt)
            .Take(MaxPerRun)
            .ToListAsync();

        var sent = 0;
        foreach (var row in due)
        {
            try
            {
                // Record first, then raise: a crash in between loses one reminder, never repeats one.
                row.StaleReminderSentAt = nowUtc;
                await TenantContext.SaveChangesAsync();
                await notificationEvents.AvailabilityStale(row.Id);
                sent++;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "The availability reminder for {AvailabilityId} failed; it is retried on the next run.", row.Id);
                TenantContext.ChangeTracker.Clear();
            }
        }

        return sent;
    }
}
