using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Chat.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Chat.Services;

/// <summary>Something worth telling the team about. <see cref="TicketId"/> names the candidate/job/stage the post is about.</summary>
/// <param name="ReminderNumber">FeedbackOverdue only: 1 or 2 (which reminder just went out).</param>
/// <param name="PendingCount">FeedbackOverdue only: how many interviewers were reminded.</param>
public sealed record ChatEvent(ChatEventKindConstants Kind, Guid TicketId, int? ReminderNumber = null, int? PendingCount = null);

public interface IChatNotifier
{
    /// <summary>Queues one post per active channel that subscribes to <paramref name="chatEvent"/>. Never throws and never waits
    /// for the network: a problem is logged and the caller's operation carries on. Nothing is posted for a confidential job.</summary>
    Task Notify(ChatEvent chatEvent);

    /// <summary>Queues a post to ONE channel regardless of its event subscriptions (the automation "post to chat" action). Returns
    /// null when the post was queued, otherwise the reason it was not (unknown or inactive channel, confidential job, nothing
    /// draining the queue). Never throws.</summary>
    Task<string?> PostToChannel(Guid channelId, Guid ticketId, string? messageTemplate);

    /// <summary>Queues an already-built message to ONE channel (the weekly digest, Chunk 63d: it is about no single ticket). Returns null when the post was queued, otherwise the reason it was not (unknown or inactive channel, nothing
    /// draining the queue). Never throws. The caller decides what the message may hold; this adds nothing to it.</summary>
    Task<string?> PostMessage(Guid channelId, ChatMessage message);
}

/// <summary>
/// Decides what a chat post says and hands it to the delivery queue (Chunk 50b). Runs on the request thread of whatever caused the
/// event, so it does only cheap reads and one queue write. What can appear in a post: the event title, the job title, the stage
/// name, a link into HireHub, and the candidate's name only when the channel's IncludeCandidateNames switch is on. Nothing else
/// is ever read here: no compensation, scorecard content, notes, or self-identification data.
/// </summary>
[ScopedLifetime]
public class ChatNotifier(
    IServiceConfiguration serviceConfiguration,
    IChatDeliveryQueue queue,
    IConfiguration configuration)
    : ServiceBase(serviceConfiguration), IChatNotifier
{
    public async Task Notify(ChatEvent chatEvent)
    {
        try
        {
            var channels = (await TenantContext.ChatChannel.AsNoTracking().Where(x => x.IsActive).ToListAsync())
                .Where(x => x.Events.Contains(chatEvent.Kind))
                .ToList();
            if (channels.Count == 0)
                return;

            var context = await LoadContext(chatEvent.TicketId);
            if (context == null || context.Confidential)
                return;

            foreach (var channel in channels)
                Enqueue(channel, BuildMessage(chatEvent, context, channel.IncludeCandidateNames));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Chat notification for {Kind} on ticket {TicketId} could not be queued.", chatEvent.Kind, chatEvent.TicketId);
        }
    }

    public async Task<string?> PostToChannel(Guid channelId, Guid ticketId, string? messageTemplate)
    {
        try
        {
            var channel = await TenantContext.ChatChannel.AsNoTracking().FirstOrDefaultAsync(x => x.Id == channelId);
            if (channel == null)
                return "The chat channel no longer exists.";
            if (!channel.IsActive)
                return "The chat channel is switched off.";

            var context = await LoadContext(ticketId);
            if (context == null)
                return "The candidate's application could not be found.";
            if (context.Confidential)
                return "Nothing is posted to chat for a confidential job.";

            var names = channel.IncludeCandidateNames;
            var text = string.IsNullOrWhiteSpace(messageTemplate)
                ? null
                : messageTemplate
                    .Replace("{candidate}", names ? context.CandidateName : "the candidate", StringComparison.OrdinalIgnoreCase)
                    .Replace("{job}", context.JobTitle, StringComparison.OrdinalIgnoreCase)
                    .Replace("{stage}", context.StageName ?? string.Empty, StringComparison.OrdinalIgnoreCase);

            var message = new ChatMessage("HireHub automation", BaseFields(context, names), context.Link, text);
            return Enqueue(channel, message) ? null : "The chat post could not be queued (chat delivery is not running, or its queue is full).";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Chat post to channel {ChannelId} for ticket {TicketId} could not be queued.", channelId, ticketId);
            return "The chat post could not be queued.";
        }
    }

    public async Task<string?> PostMessage(Guid channelId, ChatMessage message)
    {
        try
        {
            var channel = await TenantContext.ChatChannel.AsNoTracking().FirstOrDefaultAsync(x => x.Id == channelId);
            if (channel == null)
                return "The chat channel no longer exists.";
            if (!channel.IsActive)
                return "The chat channel is switched off.";

            return Enqueue(channel, message) ? null : "The chat post could not be queued (chat delivery is not running, or its queue is full).";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Chat post to channel {ChannelId} could not be queued.", channelId);
            return "The chat post could not be queued.";
        }
    }

    private bool Enqueue(TenantEntity.ChatChannel channel, ChatMessage message)
    {
        var payload = ChatPayloadBuilder.Build(channel.Provider, message);
        var queued = queue.TryEnqueue(new ChatDelivery(UserContextService.TenantId, channel.Id, payload));
        if (!queued)
            _logger.LogWarning("Chat post for channel {ChannelId} was dropped: delivery is not running or its queue is full.", channel.Id);
        return queued;
    }

    private static ChatMessage BuildMessage(ChatEvent chatEvent, TicketContext context, bool includeNames)
    {
        var fields = BaseFields(context, includeNames);

        var title = chatEvent.Kind switch
        {
            ChatEventKindConstants.NewApplication => "New application",
            ChatEventKindConstants.FeedbackOverdue => "Interview feedback overdue",
            ChatEventKindConstants.OfferAwaitingApproval => "Offer awaiting approval",
            ChatEventKindConstants.OfferAccepted => "Offer accepted",
            ChatEventKindConstants.OfferDeclined => "Offer declined",
            ChatEventKindConstants.CandidateHired => "Candidate hired",
            _ => "HireHub update",
        };

        if (chatEvent.Kind == ChatEventKindConstants.FeedbackOverdue)
        {
            if (chatEvent.PendingCount is > 0)
                fields.Add(new ChatField("Waiting on", chatEvent.PendingCount == 1 ? "1 interviewer" : $"{chatEvent.PendingCount} interviewers"));
            if (chatEvent.ReminderNumber is { } number)
                fields.Add(new ChatField("Reminder", $"{number} of 2"));
        }

        return new ChatMessage(title, fields, context.Link);
    }

    private static List<ChatField> BaseFields(TicketContext context, bool includeNames)
    {
        var fields = new List<ChatField>();
        if (includeNames)
            fields.Add(new ChatField("Candidate", context.CandidateName));
        fields.Add(new ChatField("Job", context.JobTitle));
        if (!string.IsNullOrWhiteSpace(context.StageName))
            fields.Add(new ChatField("Stage", context.StageName));
        return fields;
    }

    private async Task<TicketContext?> LoadContext(Guid ticketId)
    {
        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticketId);
        if (ticket == null)
            return null;

        var job = await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.JobId);
        var candidate = await TenantContext.Candidate.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.CandidateId);
        if (job == null || candidate == null)
            return null;

        var stage = await TenantContext.PipelineStage.AsNoTracking().Where(x => x.Id == ticket.CurrentStageId).Select(x => x.Name).FirstOrDefaultAsync();

        var baseUrl = (configuration["AppBaseUrl"] is { Length: > 0 } app ? app : configuration["PublicSiteBaseUrl"])?.Trim().TrimEnd('/');
        var link = baseUrl is { Length: > 0 } ? $"{baseUrl}/tickets/{ticket.Id}" : null;

        return new TicketContext(
            $"{candidate.FirstName} {candidate.LastName}".Trim(),
            job.Title,
            stage,
            link,
            job.IsConfidential);
    }

    private sealed record TicketContext(string CandidateName, string JobTitle, string? StageName, string? Link, bool Confidential);
}
