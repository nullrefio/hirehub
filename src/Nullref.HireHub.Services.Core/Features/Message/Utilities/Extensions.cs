using System.Text.RegularExpressions;
using Nullref.HireHub.Services.Core.Features.Message.Models;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Message.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the Message feature's services. Every
/// model is built for one caller: IsSelf/IsMine/CanDelete and the participant state are relative to
/// <c>callerPartyId</c>.</summary>
internal static class Extensions
{
    /// <summary>The identity a candidate hub session and a candidate party share: trimmed, lower
    /// case (Candidate.Email is matched case-insensitively everywhere else too).</summary>
    public static string NormalizeEmail(this string email) => email.Trim().ToLowerInvariant();

    /// <summary>The inbox preview of a body: whitespace (including line breaks) collapsed to single
    /// spaces, cut to the column length.</summary>
    public static string Preview(this string body)
    {
        var normalized = Regex.Replace(body.Trim(), @"\s+", " ");
        return normalized.Length <= TenantEntity.Conversation.MaxLengthValues.LastMessagePreview
            ? normalized
            : normalized[..TenantEntity.Conversation.MaxLengthValues.LastMessagePreview];
    }

    public static MessageModel ToModel(this TenantEntity.Message item, MessageDisplayContext display, Guid? ticketId, Guid callerPartyId)
    {
        var isMine = item.SenderPartyId == callerPartyId;
        return new MessageModel
        {
            MessageId = item.Id,
            ConversationId = item.ConversationId,
            SenderPartyId = item.SenderPartyId,
            SenderDisplayName = display.DisplayName(item.SenderPartyId, ticketId),
            Body = item.Body,
            SentTimestamp = item.SentTimestamp,
            IsMine = isMine,
            CanDelete = isMine,
        };
    }

    public static ConversationParticipantModel ToModel(this TenantEntity.ConversationParticipant item, MessageDisplayContext display, Guid? ticketId, Guid callerPartyId)
    {
        var isSelf = item.PartyId == callerPartyId;
        var partyType = display.PartyType(item.PartyId);
        return new ConversationParticipantModel
        {
            PartyId = item.PartyId,
            PartyType = partyType,
            DisplayName = display.DisplayName(item.PartyId, ticketId),
            Email = isSelf ? display.OwnEmail(item.PartyId) : null,
            CandidateId = display.ExposeCandidateId && partyType == MessagePartyTypeConstants.Candidate && ticketId != null
                && display.Tickets.TryGetValue(ticketId.Value, out var ticket)
                    ? ticket.CandidateId
                    : null,
            IsSelf = isSelf,
            IsArchived = item.IsArchived,
            LastReadTimestamp = item.LastReadTimestamp,
        };
    }

    /// <summary>Self first, then by name.</summary>
    public static List<ConversationParticipantModel> ToParticipantModels(this TenantEntity.Conversation item, MessageDisplayContext display, Guid callerPartyId)
        => item.ParticipantList
            .Select(x => x.ToModel(display, item.TicketId, callerPartyId))
            .OrderBy(x => x.IsSelf ? 0 : 1)
            .ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static ConversationModel ToModel(this TenantEntity.Conversation item, List<TenantEntity.Message> messages, MessageDisplayContext display, Guid callerPartyId)
        => new()
        {
            ConversationId = item.Id,
            TicketId = item.TicketId,
            JobTitle = display.JobTitle(item.TicketId),
            Subject = item.Subject,
            LastMessageTimestamp = item.LastMessageTimestamp,
            LastMessagePreview = item.LastMessagePreview,
            IsArchived = item.ParticipantList.Any(x => x.PartyId == callerPartyId && x.IsArchived),
            Participants = item.ToParticipantModels(display, callerPartyId),
            Messages = messages.Select(x => x.ToModel(display, item.TicketId, callerPartyId)).ToList(),
        };

    public static ConversationListModel ToListModel(this TenantEntity.Conversation item, MessageDisplayContext display, Guid callerPartyId, int unreadCount)
        => new()
        {
            ConversationId = item.Id,
            TicketId = item.TicketId,
            JobTitle = display.JobTitle(item.TicketId),
            Subject = item.Subject,
            LastMessageTimestamp = item.LastMessageTimestamp,
            LastMessagePreview = item.LastMessagePreview,
            UnreadCount = unreadCount,
            IsArchived = item.ParticipantList.Any(x => x.PartyId == callerPartyId && x.IsArchived),
            Participants = item.ToParticipantModels(display, callerPartyId),
        };
}
