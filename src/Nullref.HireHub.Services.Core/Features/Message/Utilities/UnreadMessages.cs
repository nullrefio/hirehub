using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Message.Utilities;

/// <summary>
/// The one definition of "unread" for a party: another party's live (not deleted) messages, in a conversation the party takes part in,
/// sent after the party's LastReadTimestamp (or any of them when it was never set). ConversationEngine (the inbox badge and list) and
/// the board's card signals (BoardSignalsService, Chunk 52a) both build on it.
/// </summary>
internal static class UnreadMessages
{
    /// <summary>Unread messages of the party, across all of its conversations, archived or not.</summary>
    public static IQueryable<TenantEntity.Message> ForParty(TenantDataContextType context, Guid partyId)
        => context.Message.AsNoTracking()
            .Where(x => !x.IsDeleted && x.SenderPartyId != partyId)
            .Where(x => context.ConversationParticipant.Any(p =>
                p.ConversationId == x.ConversationId
                && p.PartyId == partyId
                && (p.LastReadTimestamp == null || x.SentTimestamp > p.LastReadTimestamp)));

    /// <summary>Unread messages per ticket, in ONE query however many tickets: only tickets in <paramref name="ticketIds"/>, only
    /// conversations the party has not archived (archiving mutes a conversation, the same rule the inbox badge applies).</summary>
    public static async Task<Dictionary<Guid, int>> CountsByTicket(TenantDataContextType context, Guid partyId, IReadOnlyCollection<Guid> ticketIds)
    {
        var rows = await ForParty(context, partyId)
            .Join(context.Conversation.AsNoTracking(), m => m.ConversationId, c => c.Id, (m, c) => new { c.Id, c.TicketId })
            .Where(x => x.TicketId != null && ticketIds.Contains(x.TicketId.Value))
            .Where(x => !context.ConversationParticipant.Any(p => p.ConversationId == x.Id && p.PartyId == partyId && p.IsArchived))
            .GroupBy(x => x.TicketId!.Value)
            .Select(g => new { TicketId = g.Key, Count = g.Count() })
            .ToListAsync();

        return rows.ToDictionary(x => x.TicketId, x => x.Count);
    }
}
