using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Message.Models;
using Nullref.HireHub.Services.Core.Features.Message.Utilities;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Message.Services;

/// <summary>The recruiter side of recruiter &lt;-&gt; candidate messaging. The caller is always
/// <c>UserContextService.UserId</c>; permissions (ViewCandidates to read, EditCandidates to write)
/// are enforced at the controller, like TicketEmailService.</summary>
public interface IMessageService
{
    /// <summary>The caller's conversations, most recently active first. Archived ones are left out
    /// unless <paramref name="includeArchived"/>; <paramref name="ticketId"/> narrows to one
    /// candidacy. Never creates anything.</summary>
    [QueryMethod]
    Task<ListItemsModel<ConversationListModel>> GetConversations(Guid? ticketId, bool includeArchived);

    /// <summary>One thread with its live messages, oldest first. 404 if unknown or on a
    /// confidential job the caller cannot see; 403 if the caller is not a participant. Does not
    /// mark it read — call <see cref="MarkRead"/>.</summary>
    [QueryMethod]
    Task<ConversationModel> GetConversation(Guid conversationId);

    /// <summary>Messages the ticket's candidate. Posts into the existing conversation about that
    /// ticket if there is one; otherwise starts one. Emails the candidate (throttled).</summary>
    [CommandMethod]
    Task<ConversationModel> CreateConversation(CreateConversationModel model);

    [CommandMethod]
    Task<MessageModel> PostMessage(Guid conversationId, CreateMessageModel model);

    [CommandMethod]
    Task<ConversationModel> MarkRead(Guid conversationId);

    /// <summary>Archives or restores the conversation for the caller only.</summary>
    [CommandMethod]
    Task<ConversationModel> Archive(Guid conversationId, bool isArchived);

    /// <summary>Soft-deletes one of the caller's own messages.</summary>
    [CommandMethod]
    Task Delete(Guid messageId);

    [QueryMethod]
    Task<UnreadCountModel> GetUnreadCount();
}

/// <summary>
/// Recruiter-side messaging. Identity is the signed-in UserAccount; the thread logic itself is the
/// shared <see cref="ConversationEngine"/>. Job-scoped confidentiality follows TicketEmailService:
/// a conversation about a ticket on a confidential job the caller cannot view (or a ticket that no
/// longer exists) behaves as if it did not exist. When a recruiter writes, the candidate is
/// emailed a link to the candidate hub messages page, at most once per conversation per
/// <see cref="NotificationWindow"/>; an email failure never fails the request.
/// </summary>
[ScopedLifetime]
public class MessageService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    AdminDataContextType adminContext,
    IEmailSender emailSender,
    IConfiguration configuration,
    INotificationEvents? notificationEvents)
    : ServiceBase(serviceConfiguration), IMessageService
{
    /// <summary>Without mobile notifications (tests): nothing is written to the notification inbox. DI uses the constructor with the events.</summary>
    public MessageService(
        IServiceConfiguration serviceConfiguration,
        IJobAuthorizationService jobAuthorizationService,
        AdminDataContextType adminContext,
        IEmailSender emailSender,
        IConfiguration configuration)
        : this(serviceConfiguration, jobAuthorizationService, adminContext, emailSender, configuration, null)
    {
    }

    /// <summary>At most one "new message" email per conversation per this window.</summary>
    public static readonly TimeSpan NotificationWindow = TimeSpan.FromMinutes(10);

    private ConversationEngine? _engine;

    private ConversationEngine Engine => _engine ??= new ConversationEngine(TenantContext, HiddenTicketIds, exposeCandidateId: true);

    public async Task<ListItemsModel<ConversationListModel>> GetConversations(Guid? ticketId, bool includeArchived)
    {
        var caller = await Engine.FindStaffParty(UserContextService.UserId);
        return new ListItemsModel<ConversationListModel> { Items = await Engine.List(caller, ticketId, includeArchived) };
    }

    public async Task<ConversationModel> GetConversation(Guid conversationId)
    {
        var caller = await Engine.FindStaffParty(UserContextService.UserId);
        return await Engine.Get(caller, conversationId);
    }

    public async Task<ConversationModel> CreateConversation(CreateConversationModel model)
    {
        model.Validate();

        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == model.TicketId);
        var job = ticket == null
            ? null
            : await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.JobId);

        // Same 404-shaped confidentiality rule TicketEmailService.Send uses.
        if (job != null && job.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, job.Id))
        {
            ticket = null;
            job = null;
        }

        ticket.ThrowIfNotFound(nameof(CreateConversation));
        job.ThrowIfNotFound(nameof(CreateConversation));

        var candidate = await TenantContext.Candidate.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == ticket!.CandidateId)
            .ThrowIfNotFoundAsync(nameof(CreateConversation));

        if (string.IsNullOrWhiteSpace(candidate.Email))
            throw new RequestValidationException(nameof(CreateConversationModel.TicketId), "This candidate has no email address on file, so they cannot be messaged.");

        // The signed-in account must be a real recruiter account: a party is only ever created for one.
        if (!await TenantContext.UserAccount.AsNoTracking().AnyAsync(x => x.UserId == UserContextService.UserId))
            throw new ForbiddenException();

        var caller = await Engine.GetOrCreateStaffParty(UserContextService.UserId);
        var recipient = await Engine.GetOrCreateCandidateParty(candidate.Email.NormalizeEmail());
        var subject = string.IsNullOrWhiteSpace(model.Subject) ? job!.Title : model.Subject;

        var conversation = await Engine.Start(caller, recipient, ticket!.Id, subject, model.Body);

        await NotifyCandidate(conversation.ConversationId, conversation.Participants.FirstOrDefault(x => x.IsSelf)?.DisplayName, model.Body);
        if (notificationEvents != null)
            await notificationEvents.MessagePosted(conversation.ConversationId, caller.Id);
        return conversation;
    }

    public async Task<MessageModel> PostMessage(Guid conversationId, CreateMessageModel model)
    {
        model.Validate();

        var caller = await Engine.FindStaffParty(UserContextService.UserId);
        var message = await Engine.Post(caller, conversationId, model.Body);

        await NotifyCandidate(conversationId, message.SenderDisplayName, model.Body);
        if (notificationEvents != null && caller != null)
            await notificationEvents.MessagePosted(conversationId, caller.Id);
        return message;
    }

    public async Task<ConversationModel> MarkRead(Guid conversationId)
    {
        var caller = await Engine.FindStaffParty(UserContextService.UserId);
        return await Engine.MarkRead(caller, conversationId);
    }

    public async Task<ConversationModel> Archive(Guid conversationId, bool isArchived)
    {
        var caller = await Engine.FindStaffParty(UserContextService.UserId);
        return await Engine.Archive(caller, conversationId, isArchived);
    }

    public async Task Delete(Guid messageId)
    {
        var caller = await Engine.FindStaffParty(UserContextService.UserId);
        await Engine.DeleteMessage(caller, messageId);
    }

    public async Task<UnreadCountModel> GetUnreadCount()
    {
        var caller = await Engine.FindStaffParty(UserContextService.UserId);
        return new UnreadCountModel { Count = await Engine.UnreadCount(caller) };
    }

    /// <summary>Of the given tickets, the ones this recruiter must not see: gone (soft-deleted) or on
    /// a confidential job they cannot view.</summary>
    private async Task<HashSet<Guid>> HiddenTicketIds(IReadOnlyCollection<Guid> ticketIds)
    {
        var rows = await TenantContext.Ticket.AsNoTracking()
            .Where(x => ticketIds.Contains(x.Id))
            .Select(x => new { x.Id, x.JobId, IsConfidential = x.Job!.IsConfidential })
            .ToListAsync();

        var hidden = ticketIds.Where(id => rows.All(x => x.Id != id)).ToHashSet();

        var viewableJobs = new Dictionary<Guid, bool>();
        foreach (var row in rows.Where(x => x.IsConfidential))
        {
            if (!viewableJobs.TryGetValue(row.JobId, out var canView))
            {
                canView = await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, row.JobId);
                viewableJobs[row.JobId] = canView;
            }

            if (!canView)
                hidden.Add(row.Id);
        }

        return hidden;
    }

    /// <summary>Emails the candidate participant a link to the thread. Best effort by design: no
    /// configured site URL, an archived conversation (archiving mutes), the throttle window, or any
    /// failure all just skip the email.</summary>
    private async Task NotifyCandidate(Guid conversationId, string? senderName, string body)
    {
        try
        {
            var baseUrl = configuration["PublicSiteBaseUrl"]?.Trim().TrimEnd('/') ?? string.Empty;
            if (baseUrl.Length == 0)
            {
                _logger.LogWarning("Candidate message email not sent for tenant {TenantId}: PublicSiteBaseUrl is not configured.", UserContextService.TenantId);
                return;
            }

            var participant = await TenantContext.ConversationParticipant
                .Include(x => x.Party)
                .FirstOrDefaultAsync(x => x.ConversationId == conversationId && x.Party!.CandidateEmail != null);
            if (participant?.Party?.CandidateEmail == null || participant.IsArchived)
                return;

            var now = DateTime.UtcNow;
            if (participant.LastNotifiedTimestamp != null && now - participant.LastNotifiedTimestamp.Value < NotificationWindow)
                return;

            // MOBILE-APP-PLAN.md section 7.4: a candidate who has the app (an active device with a push token) and has not switched NewMessage push off is pushed
            // first, so the email is held back; HeldMessageEmailService sends it after HeldMessageEmailService.HoldBack, but only if the message is still unread.
            // LastNotifiedTimestamp is NOT set here, so the throttle starts when the held email really goes out. Candidates without a device are emailed now, as before.
            if (await PushAvailability.HasPushDevice(TenantContext, participant.PartyId, NotificationTypeConstants.NewMessage))
                return;

            var slug = await adminContext.Tenant.AsNoTracking()
                .Where(x => x.Id == UserContextService.TenantId)
                .Select(x => x.Slug)
                .FirstOrDefaultAsync();
            if (string.IsNullOrEmpty(slug))
            {
                _logger.LogWarning("Candidate message email not sent: tenant {TenantId} has no slug.", UserContextService.TenantId);
                return;
            }

            var companyName = await TenantContext.Company.AsNoTracking().Select(x => x.Name).FirstOrDefaultAsync();
            var company = string.IsNullOrWhiteSpace(companyName) ? "the company" : companyName;
            var sender = string.IsNullOrWhiteSpace(senderName) ? "A recruiter" : senderName;
            var about = await TenantContext.Conversation.AsNoTracking()
                .Where(x => x.Id == conversationId)
                .Select(x => x.Subject)
                .FirstAsync();
            var link = $"{baseUrl}/careers/{slug}/my/messages/{conversationId}";

            await emailSender.Send(
                participant.Party.CandidateEmail,
                CandidateMessageEmail.Subject(company, about),
                CandidateMessageEmail.Body(company, sender, about, body, link));

            participant.LastNotifiedTimestamp = now;
            await TenantContext.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Candidate message email failed for conversation {ConversationId}; the message itself was saved.", conversationId);
        }
    }
}
