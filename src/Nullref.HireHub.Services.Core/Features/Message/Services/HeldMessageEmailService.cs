using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Message.Utilities;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Message.Services;

public interface IHeldMessageEmailService
{
    /// <summary>Sends the "new message" emails that <see cref="MessageService"/> held back for candidates who have the app (MOBILE-APP-PLAN.md section 7.4):
    /// the push went out first, and if the message is still unread <see cref="HeldMessageEmailService.HoldBack"/> later the email follows. Returns how many were sent.
    /// Idempotent: the conversation participant's LastNotifiedTimestamp records the send. Never throws for one bad row. Not exposed as a command.</summary>
    Task<int> SendDue();
}

/// <summary>
/// The second half of the email hold-back. The held emails have no table of their own: the NewMessage <c>Notification</c> row (written for every message to a
/// candidate) is the marker. A notification older than <see cref="HoldBack"/> (and younger than <see cref="GiveUp"/>) still needs an email when its recipient
/// has not been emailed about the conversation since (LastNotifiedTimestamp), has not archived it, has not read it (neither the inbox row nor the conversation),
/// and an unread staff message is still there. A notification whose message was already emailed immediately (candidate without a device) is covered by the same
/// LastNotifiedTimestamp comparison, so nothing is sent twice. The same <see cref="MessageService.NotificationWindow"/> throttle applies as for immediate emails.
/// RestApi's scheduler calls this once a minute per tenant; there is no distributed lock, so it runs in exactly one host.
/// </summary>
[ScopedLifetime]
public class HeldMessageEmailService(
    IServiceConfiguration serviceConfiguration,
    AdminDataContextType adminContext,
    IEmailSender emailSender,
    IConfiguration configuration)
    : ServiceBase(serviceConfiguration), IHeldMessageEmailService
{
    public static readonly TimeSpan HoldBack = TimeSpan.FromMinutes(15);

    /// <summary>A held email still unsent this long after the message is dropped (a long outage should not send day-old "new message" mails).</summary>
    public static readonly TimeSpan GiveUp = TimeSpan.FromHours(24);

    private const int MaxPerRun = 200;

    public async Task<int> SendDue()
    {
        var now = DateTime.UtcNow;
        var due = await TenantContext.Notification.AsNoTracking()
            .Where(x => x.Type == NotificationTypeConstants.NewMessage && x.ReadAt == null && x.CreatedAt <= now - HoldBack && x.CreatedAt > now - GiveUp)
            .OrderBy(x => x.CreatedAt)
            .Take(MaxPerRun)
            .ToListAsync();
        if (due.Count == 0)
            return 0;

        var baseUrl = configuration["PublicSiteBaseUrl"]?.Trim().TrimEnd('/') ?? string.Empty;
        if (baseUrl.Length == 0)
            return 0;

        var slug = await adminContext.Tenant.AsNoTracking()
            .Where(x => x.Id == UserContextService.TenantId)
            .Select(x => x.Slug)
            .FirstOrDefaultAsync();
        if (string.IsNullOrEmpty(slug))
            return 0;

        var companyName = await TenantContext.Company.AsNoTracking().Select(x => x.Name).FirstOrDefaultAsync();
        var company = string.IsNullOrWhiteSpace(companyName) ? "the company" : companyName;

        var sent = 0;
        foreach (var notification in due)
        {
            try
            {
                if (await SendOne(notification, baseUrl, slug, company, now))
                    sent++;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "A held-back message email failed for notification {NotificationId}; it is retried on the next run.", notification.Id);
                TenantContext.ChangeTracker.Clear();
            }
        }

        return sent;
    }

    private async Task<bool> SendOne(TenantEntity.Notification notification, string baseUrl, string slug, string company, DateTime now)
    {
        if (!notification.DataJson.TryGetValue("conversationId", out var raw) || !Guid.TryParse(raw, out var conversationId))
            return false;

        var participant = await TenantContext.ConversationParticipant
            .Include(x => x.Party)
            .FirstOrDefaultAsync(x => x.ConversationId == conversationId && x.PartyId == notification.PartyId);
        var email = participant?.Party?.CandidateEmail;
        if (participant == null || email == null || participant.IsArchived)
            return false;

        // Emailed since the message (the throttle window counts too): covered, including the case where it was emailed immediately.
        if (participant.LastNotifiedTimestamp != null && notification.CreatedAt - participant.LastNotifiedTimestamp.Value < MessageService.NotificationWindow)
            return false;

        // Still unread: the newest live message from someone else, newer than the participant's last read.
        var unread = await TenantContext.Message.AsNoTracking()
            .Where(x => x.ConversationId == conversationId && x.SenderPartyId != notification.PartyId && !x.IsDeleted
                && (participant.LastReadTimestamp == null || x.SentTimestamp > participant.LastReadTimestamp))
            .OrderByDescending(x => x.SentTimestamp)
            .Select(x => new { x.Body, x.SenderParty!.StaffUserId })
            .FirstOrDefaultAsync();
        if (unread == null)
            return false;

        var senderName = unread.StaffUserId == null
            ? null
            : await TenantContext.UserAccount.AsNoTracking()
                .Where(x => x.UserId == unread.StaffUserId)
                .Select(x => (x.FirstName + " " + x.LastName).Trim())
                .FirstOrDefaultAsync();
        var sender = string.IsNullOrWhiteSpace(senderName) ? "A recruiter" : senderName;
        var about = await TenantContext.Conversation.AsNoTracking()
            .Where(x => x.Id == conversationId)
            .Select(x => x.Subject)
            .FirstOrDefaultAsync() ?? string.Empty;
        var link = $"{baseUrl}/careers/{slug}/my/messages/{conversationId}";

        await emailSender.Send(email, CandidateMessageEmail.Subject(company, about), CandidateMessageEmail.Body(company, sender, about, unread.Body, link));

        participant.LastNotifiedTimestamp = now;
        await TenantContext.SaveChangesAsync();
        return true;
    }
}
