using System.Globalization;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Notification.Services;

public interface IScheduledPushService
{
    /// <summary>Raises the time-based notifications that no user action triggers (MOBILE-APP-PLAN.md sections 5.4 and 6.5): InterviewSoon for the staff users on an interview
    /// that starts within <see cref="ScheduledPushService.SoonWindow"/>, and InterviewReminder for the candidate 24 hours and 1 hour before. Idempotent: a given
    /// recipient gets each (interview, start time, reminder) once, however often this runs. Returns how many notifications were written. Not exposed as a command.</summary>
    Task<int> PublishInterviewNotifications();
}

/// <summary>
/// The scheduler half of the interview pushes; RestApi's PushSchedulerBackgroundService calls it once a minute per tenant. Idempotency is read from the
/// notification rows themselves (the <c>interviewPanelId</c>, <c>scheduledStart</c> and, for candidates, <c>reminder</c> entries of DataJson), so there is no
/// extra state: a rescheduled interview (a new start time) is announced again, a repeat run is not. Copy is generic (no names, no places) and routes open the
/// candidate or the application. Interviews that were booked less than a reminder's lead time before they start get no such reminder (24 hours / 1 hour).
/// </summary>
[ScopedLifetime]
public class ScheduledPushService(IServiceConfiguration serviceConfiguration, INotificationPublisher publisher)
    : ServiceBase(serviceConfiguration), IScheduledPushService
{
    public static readonly TimeSpan SoonWindow = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan DayAhead = TimeSpan.FromHours(24);
    public static readonly TimeSpan HourAhead = TimeSpan.FromHours(1);

    public const string ReminderDay = "24h";
    public const string ReminderHour = "1h";

    private const int MaxPanelsPerRun = 200;

    public async Task<int> PublishInterviewNotifications()
    {
        var now = DateTime.UtcNow;
        var panels = await TenantContext.InterviewPanel.AsNoTracking()
            .Where(x => x.Status == InterviewPanelStatusConstants.Scheduled && x.ScheduledStart > now && x.ScheduledStart <= now + DayAhead)
            .OrderBy(x => x.ScheduledStart)
            .Take(MaxPanelsPerRun)
            .Include(x => x.Participants)
            .ToListAsync();
        if (panels.Count == 0)
            return 0;

        var panelKeys = panels.Select(x => x.Id.ToString()).ToHashSet();
        var existing = (await TenantContext.Notification.AsNoTracking()
                .Where(x => x.Type == NotificationTypeConstants.InterviewSoon || x.Type == NotificationTypeConstants.InterviewReminder)
                .Where(x => x.CreatedAt > now - TimeSpan.FromDays(2))
                .ToListAsync())
            .Where(x => x.DataJson.TryGetValue("interviewPanelId", out var id) && id != null && panelKeys.Contains(id))
            .Select(x => Key(x.PartyId, x.Type, x.DataJson.GetValueOrDefault("interviewPanelId"), x.DataJson.GetValueOrDefault("scheduledStart"), x.DataJson.GetValueOrDefault("reminder")))
            .ToHashSet();

        var written = 0;
        foreach (var panel in panels)
        {
            var untilStart = panel.ScheduledStart - now;
            var start = panel.ScheduledStart.ToString("O", CultureInfo.InvariantCulture);

            if (untilStart <= SoonWindow)
                written += await PublishSoon(panel, start, existing);

            var reminder = untilStart <= HourAhead ? ReminderHour : ReminderDay;
            var lead = reminder == ReminderHour ? HourAhead : DayAhead;
            if (panel.CreatedTimestamp <= panel.ScheduledStart - lead)
                written += await PublishReminder(panel, start, reminder, existing);
        }

        return written;
    }

    private async Task<int> PublishSoon(TenantEntity.InterviewPanel panel, string start, HashSet<string> existing)
    {
        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == panel.TicketId);
        if (ticket == null)
            return 0;

        var userIds = panel.Participants.Select(x => x.UserId).Distinct().ToList();
        var active = (await TenantContext.UserAccount.AsNoTracking()
                .Where(x => x.IsActive && userIds.Contains(x.UserId))
                .Select(x => x.UserId)
                .ToListAsync())
            .ToHashSet();

        var parties = new List<Guid>();
        foreach (var userId in userIds.Where(active.Contains))
        {
            var partyId = await MobileSessionEngine.GetOrCreateStaffPartyId(TenantContext, userId);
            if (!existing.Contains(Key(partyId, NotificationTypeConstants.InterviewSoon, panel.Id.ToString(), start, null)))
                parties.Add(partyId);
        }

        if (parties.Count == 0)
            return 0;

        await publisher.Publish(parties, NotificationTypeConstants.InterviewSoon,
            new NotificationPayload("Interview starting soon", "An interview you are on starts in about 30 minutes.", NotificationRoutes.RecruiterInterviews,
                new Dictionary<string, string?>
                {
                    ["interviewPanelId"] = panel.Id.ToString(),
                    ["scheduledStart"] = start,
                    ["ticketId"] = ticket.Id.ToString(),
                    ["candidateId"] = ticket.CandidateId.ToString(),
                }));
        foreach (var partyId in parties)
            existing.Add(Key(partyId, NotificationTypeConstants.InterviewSoon, panel.Id.ToString(), start, null));
        return parties.Count;
    }

    private async Task<int> PublishReminder(TenantEntity.InterviewPanel panel, string start, string reminder, HashSet<string> existing)
    {
        var email = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.Id == panel.TicketId)
            .Select(x => x.Candidate!.Email)
            .FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(email))
            return 0;

        var partyId = await MobileSessionEngine.GetOrCreateCandidatePartyId(TenantContext, email.Trim().ToLowerInvariant());
        var key = Key(partyId, NotificationTypeConstants.InterviewReminder, panel.Id.ToString(), start, reminder);
        if (existing.Contains(key))
            return 0;

        var (title, body) = reminder == ReminderHour
            ? ("Interview in 1 hour", "Your interview starts in about an hour. Open the app for the details.")
            : ("Interview tomorrow", "You have an interview coming up in about 24 hours. Open the app for the details.");
        await publisher.Publish([partyId], NotificationTypeConstants.InterviewReminder,
            new NotificationPayload(title, body, NotificationRoutes.CandidateApplication(panel.TicketId),
                new Dictionary<string, string?>
                {
                    ["interviewPanelId"] = panel.Id.ToString(),
                    ["scheduledStart"] = start,
                    ["ticketId"] = panel.TicketId.ToString(),
                    ["reminder"] = reminder,
                }));
        existing.Add(key);
        return 1;
    }

    private static string Key(Guid partyId, NotificationTypeConstants type, string? panelId, string? start, string? reminder)
        => $"{partyId}|{(int)type}|{panelId}|{start}|{reminder}";
}
