using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.Message.Models;
using Nullref.HireHub.Services.Core.Features.Message.Utilities;
using Nullref.HireHub.Services.Core.Features.Notification.Services;

namespace Nullref.HireHub.Services.Core.Features.Message.Services;

/// <summary>The candidate side of recruiter &lt;-&gt; candidate messaging (candidate hub). The
/// caller is only ever the candidate session; the same operations as <see cref="IMessageService"/>.</summary>
public interface ICandidateMessageService
{
    [QueryMethod]
    Task<ListItemsModel<ConversationListModel>> GetConversations(Guid? ticketId, bool includeArchived);

    [QueryMethod]
    Task<ConversationModel> GetConversation(Guid conversationId);

    /// <summary>Messages the recruiter of one of the caller's own applications (the ticket's
    /// assignee, else the job's recruiter). Posts into the existing conversation about that
    /// application if there is one.</summary>
    [CommandMethod]
    Task<ConversationModel> CreateConversation(CreateConversationModel model);

    [CommandMethod]
    Task<MessageModel> PostMessage(Guid conversationId, CreateMessageModel model);

    [CommandMethod]
    Task<ConversationModel> MarkRead(Guid conversationId);

    [CommandMethod]
    Task<ConversationModel> Archive(Guid conversationId, bool isArchived);

    [CommandMethod]
    Task Delete(Guid messageId);

    [QueryMethod]
    Task<UnreadCountModel> GetUnreadCount();
}

/// <summary>
/// Candidate-side messaging. Like CandidateHubService, the candidate is identified only by
/// <see cref="ICandidateContextService"/> (tenant + normalized email from a validated session
/// token), never by anything in the request, and it fails closed: with no usable identity (no
/// session, or a session for another tenant than the ambient one) reads return nothing and writes
/// are refused. Candidate.Email is not unique, so "own application" means any Candidate row of the
/// tenant whose lower-cased email matches the session's. A candidate has no confidential-job
/// concept: the tickets involved are their own.
/// </summary>
[ScopedLifetime]
public class CandidateMessageService(
    IServiceConfiguration serviceConfiguration,
    ICandidateContextService candidateContext,
    INotificationEvents? notificationEvents)
    : ServiceBase(serviceConfiguration), ICandidateMessageService
{
    /// <summary>Without mobile notifications (tests): nothing is written to the notification inbox. DI uses the constructor with the events.</summary>
    public CandidateMessageService(IServiceConfiguration serviceConfiguration, ICandidateContextService candidateContext)
        : this(serviceConfiguration, candidateContext, null)
    {
    }

    private ConversationEngine? _engine;

    private ConversationEngine Engine => _engine ??= new ConversationEngine(TenantContext, _ => Task.FromResult(new HashSet<Guid>()), exposeCandidateId: false);

    public async Task<ListItemsModel<ConversationListModel>> GetConversations(Guid? ticketId, bool includeArchived)
    {
        var caller = await FindCaller();
        return new ListItemsModel<ConversationListModel> { Items = await Engine.List(caller, ticketId, includeArchived) };
    }

    public async Task<ConversationModel> GetConversation(Guid conversationId)
        => await Engine.Get(await FindCaller(), conversationId);

    public async Task<ConversationModel> CreateConversation(CreateConversationModel model)
    {
        model.Validate();

        var email = CurrentEmail() ?? throw new ForbiddenException();

        // Only the candidate's own applications: someone else's ticket is indistinguishable from an
        // unknown one (404), like the confidentiality rule on the recruiter side.
        var ticket = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.Id == model.TicketId && x.Candidate!.Email != null && x.Candidate.Email.ToLower() == email)
            .Select(x => new { x.Id, x.AssignedToUserId, RecruiterUserId = x.Job!.RecruiterUserId, JobTitle = x.Job!.Title })
            .FirstOrDefaultAsync();
        ticket.ThrowIfNotFound(nameof(CreateConversation));

        var staffUserId = await FindRecipientStaffUserId(ticket!.AssignedToUserId, ticket.RecruiterUserId)
            ?? throw new RequestValidationException(nameof(CreateConversationModel.TicketId), "No recruiter is available for this application yet.");

        var caller = await Engine.GetOrCreateCandidateParty(email);
        var recipient = await Engine.GetOrCreateStaffParty(staffUserId);
        var subject = string.IsNullOrWhiteSpace(model.Subject) ? ticket.JobTitle : model.Subject;

        var conversation = await Engine.Start(caller, recipient, ticket.Id, subject, model.Body);
        if (notificationEvents != null)
            await notificationEvents.MessagePosted(conversation.ConversationId, caller.Id);
        return conversation;
    }

    public async Task<MessageModel> PostMessage(Guid conversationId, CreateMessageModel model)
    {
        model.Validate();

        var caller = await FindCaller();
        var message = await Engine.Post(caller, conversationId, model.Body);
        if (notificationEvents != null && caller != null)
            await notificationEvents.MessagePosted(conversationId, caller.Id);
        return message;
    }

    public async Task<ConversationModel> MarkRead(Guid conversationId)
        => await Engine.MarkRead(await FindCaller(), conversationId);

    public async Task<ConversationModel> Archive(Guid conversationId, bool isArchived)
        => await Engine.Archive(await FindCaller(), conversationId, isArchived);

    public async Task Delete(Guid messageId)
        => await Engine.DeleteMessage(await FindCaller(), messageId);

    public async Task<UnreadCountModel> GetUnreadCount()
        => new() { Count = await Engine.UnreadCount(await FindCaller()) };

    /// <summary>The ticket's assignee if they are an active account, else the job's recruiter if
    /// they are; null when neither is.</summary>
    private async Task<Guid?> FindRecipientStaffUserId(Guid? assignedToUserId, Guid? recruiterUserId)
    {
        var preferred = new[] { assignedToUserId, recruiterUserId }
            .Where(x => x != null)
            .Select(x => x!.Value)
            .Distinct()
            .ToList();
        if (preferred.Count == 0)
            return null;

        var active = await TenantContext.UserAccount.AsNoTracking()
            .Where(x => preferred.Contains(x.UserId) && x.IsActive)
            .Select(x => x.UserId)
            .ToListAsync();

        return preferred.Where(active.Contains).Select(x => (Guid?)x).FirstOrDefault();
    }

    /// <summary>The candidate's party if they have ever taken part in a conversation; null for no
    /// usable identity or a candidate with no conversations yet. Never creates one.</summary>
    private async Task<TenantEntity.Party?> FindCaller()
    {
        var email = CurrentEmail();
        return email == null ? null : await Engine.FindCandidateParty(email);
    }

    /// <summary>The session's lower-cased email, or null when there is no usable candidate identity
    /// (no session, or a session for a different tenant than the ambient one). Fails closed: null
    /// means "match nothing". Same rule as CandidateHubService.</summary>
    private string? CurrentEmail()
    {
        if (!candidateContext.HasCandidate || candidateContext.TenantId != UserContextService.TenantId)
            return null;

        return candidateContext.Email!.NormalizeEmail();
    }
}
