using System.Linq.Expressions;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Message.Models;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Message.Utilities;

/// <summary>
/// The thread logic shared by MessageService (recruiter side) and CandidateMessageService
/// (candidate side), so it exists once. Everything here is positional, never role-based: a caller
/// may read or post only in a conversation they are a participant of, and delete only a message
/// they wrote. The caller is always passed in as a resolved <see cref="TenantEntity.Party"/> (or
/// null when the account has never taken part in any conversation, which behaves as "member of
/// nothing"); nothing here reads a caller id off the request.
///
/// The two services differ only in who the caller is and in which tickets they may see, so the
/// latter is injected: <paramref name="hiddenTicketIds"/> returns, out of the ticket ids it is
/// given, the ones the caller must not see. A conversation on a hidden ticket behaves as if it did
/// not exist (404), the same 404-shaped rule TicketEmailService uses for confidential jobs.
///
/// One rule is structural: a conversation has exactly one recruiter and one candidate
/// (<see cref="Start"/> refuses any other pairing), which is the northwindtherapy "at most one
/// facility user per thread" rule made stricter — nothing else can add a participant.
/// </summary>
internal sealed class ConversationEngine(
    TenantDataContextType context,
    Func<IReadOnlyCollection<Guid>, Task<HashSet<Guid>>> hiddenTicketIds,
    bool exposeCandidateId)
{
    // ---------- parties ----------

    public Task<TenantEntity.Party?> FindStaffParty(Guid userId)
        => context.Party.AsNoTracking().FirstOrDefaultAsync(x => x.StaffUserId == userId);

    public Task<TenantEntity.Party?> FindCandidateParty(string emailNormalized)
        => context.Party.AsNoTracking().FirstOrDefaultAsync(x => x.CandidateEmail == emailNormalized);

    public Task<TenantEntity.Party> GetOrCreateStaffParty(Guid userId)
        => GetOrCreateParty(x => x.StaffUserId == userId, () => new TenantEntity.Party { StaffUserId = userId });

    public Task<TenantEntity.Party> GetOrCreateCandidateParty(string emailNormalized)
        => GetOrCreateParty(x => x.CandidateEmail == emailNormalized, () => new TenantEntity.Party { CandidateEmail = emailNormalized });

    /// <summary>Lazy create: an account gets its Party the first time it takes part in a
    /// conversation. Two requests can race to create the same one; the unique partial indexes make
    /// the loser's insert fail, and it then reads the winner's row.</summary>
    private async Task<TenantEntity.Party> GetOrCreateParty(Expression<Func<TenantEntity.Party, bool>> match, Func<TenantEntity.Party> create)
    {
        var existing = await context.Party.AsNoTracking().FirstOrDefaultAsync(match);
        if (existing != null)
            return existing;

        var party = create();
        context.Party.Add(party);
        try
        {
            await context.SaveChangesAsync();
            return party;
        }
        catch (DbUpdateException)
        {
            context.Entry(party).State = EntityState.Detached;
            var winner = await context.Party.AsNoTracking().FirstOrDefaultAsync(match);
            if (winner == null)
                throw;

            return winner;
        }
    }

    // ---------- reads ----------

    public async Task<List<ConversationListModel>> List(TenantEntity.Party? caller, Guid? ticketId, bool includeArchived)
    {
        if (caller == null)
            return [];

        var conversationIds = await context.ConversationParticipant.AsNoTracking()
            .Where(x => x.PartyId == caller.Id && (includeArchived || !x.IsArchived))
            .Select(x => x.ConversationId)
            .ToListAsync();
        if (conversationIds.Count == 0)
            return [];

        var query = context.Conversation.AsNoTracking()
            .Include(x => x.ParticipantList)
            .Where(x => conversationIds.Contains(x.Id));
        if (ticketId != null)
            query = query.Where(x => x.TicketId == ticketId);

        var conversations = await query
            .OrderByDescending(x => x.LastMessageTimestamp)
            .ToListAsync();

        var hidden = await Hidden(conversations.Select(x => x.TicketId));
        conversations = conversations.Where(x => x.TicketId == null || !hidden.Contains(x.TicketId.Value)).ToList();

        var display = await LoadDisplay(conversations);
        var unread = await UnreadCounts(caller.Id);

        return conversations
            .Select(x => x.ToListModel(display, caller.Id, unread.GetValueOrDefault(x.Id)))
            .ToList();
    }

    public async Task<ConversationModel> Get(TenantEntity.Party? caller, Guid conversationId)
    {
        var conversation = await LoadForCaller(caller, conversationId, tracked: false);

        var messages = await context.Message.AsNoTracking()
            .Where(x => x.ConversationId == conversationId && !x.IsDeleted)
            .OrderBy(x => x.SentTimestamp)
            .ToListAsync();

        var display = await LoadDisplay([conversation]);
        return conversation.ToModel(messages, display, caller!.Id);
    }

    /// <summary>Unread messages across the caller's non-archived conversations (archiving mutes a
    /// conversation, so it stops counting toward the badge), excluding conversations on tickets the
    /// caller cannot see.</summary>
    public async Task<int> UnreadCount(TenantEntity.Party? caller)
    {
        if (caller == null)
            return 0;

        var counts = await UnreadCounts(caller.Id);
        if (counts.Count == 0)
            return 0;

        var conversationIds = counts.Keys.ToList();
        var archived = (await context.ConversationParticipant.AsNoTracking()
            .Where(x => x.PartyId == caller.Id && x.IsArchived && conversationIds.Contains(x.ConversationId))
            .Select(x => x.ConversationId)
            .ToListAsync()).ToHashSet();
        var tickets = await context.Conversation.AsNoTracking()
            .Where(x => conversationIds.Contains(x.Id))
            .Select(x => new { x.Id, x.TicketId })
            .ToListAsync();
        var hidden = await Hidden(tickets.Select(x => x.TicketId));
        var hiddenConversations = tickets
            .Where(x => x.TicketId != null && hidden.Contains(x.TicketId.Value))
            .Select(x => x.Id)
            .ToHashSet();

        return counts
            .Where(x => !archived.Contains(x.Key) && !hiddenConversations.Contains(x.Key))
            .Sum(x => x.Value);
    }

    // ---------- writes ----------

    /// <summary>Starts a conversation about <paramref name="ticketId"/> between the caller and the
    /// recipient with <paramref name="body"/> as its first message. If they already have a
    /// conversation about that ticket, the body is posted into it instead (one thread per ticket
    /// per pair).</summary>
    public async Task<ConversationModel> Start(TenantEntity.Party caller, TenantEntity.Party recipient, Guid ticketId, string subject, string body)
    {
        // Exactly one recruiter and one candidate: two recruiters (or two candidates) can never be
        // put in one thread, so a candidate cannot bridge two recruiters and a recruiter cannot
        // read another recruiter's conversation with a candidate.
        var staffCount = (caller.StaffUserId != null ? 1 : 0) + (recipient.StaffUserId != null ? 1 : 0);
        if (caller.Id == recipient.Id || staffCount != 1)
            throw new ForbiddenException();

        var existingId = await context.Conversation.AsNoTracking()
            .Where(x => x.TicketId == ticketId
                && x.ParticipantList.Any(p => p.PartyId == caller.Id)
                && x.ParticipantList.Any(p => p.PartyId == recipient.Id))
            .OrderBy(x => x.CreatedTimestamp)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync();
        if (existingId != null)
        {
            await Post(caller, existingId.Value, body);
            return await Get(caller, existingId.Value);
        }

        var now = DateTime.UtcNow;
        var conversation = new TenantEntity.Conversation
        {
            TicketId = ticketId,
            Subject = subject,
            LastMessageTimestamp = now,
            LastMessagePreview = body.Preview(),
        };
        conversation.ParticipantList.Add(new TenantEntity.ConversationParticipant { PartyId = caller.Id, LastReadTimestamp = now });
        conversation.ParticipantList.Add(new TenantEntity.ConversationParticipant { PartyId = recipient.Id });
        conversation.MessageList.Add(new TenantEntity.Message { SenderPartyId = caller.Id, Body = body, SentTimestamp = now });

        context.Conversation.Add(conversation);
        await context.SaveChangesAsync();

        return await Get(caller, conversation.Id);
    }

    public async Task<MessageModel> Post(TenantEntity.Party? caller, Guid conversationId, string body)
    {
        var conversation = await LoadForCaller(caller, conversationId, tracked: true);
        var mine = conversation.ParticipantList.Single(x => x.PartyId == caller!.Id);

        var now = DateTime.UtcNow;
        var message = new TenantEntity.Message
        {
            ConversationId = conversation.Id,
            SenderPartyId = caller!.Id,
            Body = body,
            SentTimestamp = now,
        };
        context.Message.Add(message);

        conversation.LastMessageTimestamp = now;
        conversation.LastMessagePreview = body.Preview();

        // Writing is reading your own message, and writing into a conversation you archived brings
        // it back; the other side's read/archive state is theirs and stays untouched.
        mine.LastReadTimestamp = now;
        mine.IsArchived = false;

        await context.SaveChangesAsync();

        var display = await LoadDisplay([conversation]);
        return message.ToModel(display, conversation.TicketId, caller.Id);
    }

    public async Task<ConversationModel> MarkRead(TenantEntity.Party? caller, Guid conversationId)
    {
        var conversation = await LoadForCaller(caller, conversationId, tracked: true);
        conversation.ParticipantList.Single(x => x.PartyId == caller!.Id).LastReadTimestamp = DateTime.UtcNow;
        await context.SaveChangesAsync();

        return await Get(caller, conversationId);
    }

    public async Task<ConversationModel> Archive(TenantEntity.Party? caller, Guid conversationId, bool isArchived)
    {
        var conversation = await LoadForCaller(caller, conversationId, tracked: true);
        conversation.ParticipantList.Single(x => x.PartyId == caller!.Id).IsArchived = isArchived;
        await context.SaveChangesAsync();

        return await Get(caller, conversationId);
    }

    /// <summary>Soft delete, author only, then re-derives the conversation's denormalised last
    /// message from what is left.</summary>
    public async Task DeleteMessage(TenantEntity.Party? caller, Guid messageId)
    {
        var message = await context.Message.FirstOrDefaultAsync(x => x.Id == messageId && !x.IsDeleted);
        message.ThrowIfNotFound(nameof(DeleteMessage));

        if (caller == null || message!.SenderPartyId != caller.Id)
            throw new ForbiddenException();

        var conversation = await context.Conversation.FirstAsync(x => x.Id == message.ConversationId);
        if (conversation.TicketId != null && (await Hidden([conversation.TicketId])).Contains(conversation.TicketId.Value))
            throw new EntityNotFoundException(nameof(DeleteMessage));

        message.IsDeleted = true;

        var newest = await context.Message.AsNoTracking()
            .Where(x => x.ConversationId == conversation.Id && !x.IsDeleted && x.Id != message.Id)
            .OrderByDescending(x => x.SentTimestamp)
            .FirstOrDefaultAsync();

        conversation.LastMessageTimestamp = newest?.SentTimestamp
            ?? (conversation.CreatedTimestamp != default ? conversation.CreatedTimestamp : message.SentTimestamp);
        conversation.LastMessagePreview = newest?.Body.Preview();

        await context.SaveChangesAsync();
    }

    // ---------- internals ----------

    /// <summary>The conversation with its participants, or 404 (unknown, or on a ticket the caller
    /// cannot see) / 403 (exists but the caller is not a participant). Not-a-participant is
    /// checked first so a hidden ticket is never revealed to a stranger.</summary>
    private async Task<TenantEntity.Conversation> LoadForCaller(TenantEntity.Party? caller, Guid conversationId, bool tracked)
    {
        IQueryable<TenantEntity.Conversation> query = context.Conversation.Include(x => x.ParticipantList);
        if (!tracked)
            query = query.AsNoTracking();

        var conversation = await query.FirstOrDefaultAsync(x => x.Id == conversationId);
        conversation.ThrowIfNotFound(nameof(LoadForCaller));

        if (caller == null || conversation!.ParticipantList.All(x => x.PartyId != caller.Id))
            throw new ForbiddenException();

        if (conversation.TicketId != null && (await Hidden([conversation.TicketId])).Contains(conversation.TicketId.Value))
            throw new EntityNotFoundException(nameof(LoadForCaller));

        return conversation;
    }

    private async Task<HashSet<Guid>> Hidden(IEnumerable<Guid?> ticketIds)
    {
        var ids = ticketIds.Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        if (ids.Count == 0)
            return [];

        return await hiddenTicketIds(ids);
    }

    /// <summary>Other people's live messages newer than the party's LastReadTimestamp, per
    /// conversation. Reads only; never creates a party.</summary>
    private async Task<Dictionary<Guid, int>> UnreadCounts(Guid partyId)
    {
        var rows = await UnreadMessages.ForParty(context, partyId)
            .GroupBy(x => x.ConversationId)
            .Select(x => new { ConversationId = x.Key, Count = x.Count() })
            .ToListAsync();

        return rows.ToDictionary(x => x.ConversationId, x => x.Count);
    }

    private async Task<MessageDisplayContext> LoadDisplay(List<TenantEntity.Conversation> conversations)
    {
        var partyIds = conversations.SelectMany(x => x.ParticipantList).Select(x => x.PartyId).Distinct().ToList();
        var parties = new List<TenantEntity.Party>();
        if (partyIds.Count > 0)
            parties = await context.Party.AsNoTracking().Where(x => partyIds.Contains(x.Id)).ToListAsync();

        var staffIds = parties.Where(x => x.StaffUserId != null).Select(x => x.StaffUserId!.Value).ToList();
        var emails = parties.Where(x => x.CandidateEmail != null).Select(x => x.CandidateEmail!).ToList();
        var ticketIds = conversations.Where(x => x.TicketId != null).Select(x => x.TicketId!.Value).Distinct().ToList();

        var staff = new List<StaffRow>();
        if (staffIds.Count > 0)
            staff = await context.UserAccount.AsNoTracking()
                .Where(x => staffIds.Contains(x.UserId))
                .Select(x => new StaffRow(x.UserId, x.FirstName, x.LastName, x.Email))
                .ToListAsync();

        var candidates = new List<CandidateNameRow>();
        if (emails.Count > 0)
            candidates = await context.Candidate.AsNoTracking()
                .Where(x => x.Email != null && emails.Contains(x.Email.ToLower()))
                .OrderByDescending(x => x.CreatedTimestamp)
                .Select(x => new CandidateNameRow(x.Email!.ToLower(), x.FirstName, x.LastName))
                .ToListAsync();

        var tickets = new List<TicketRow>();
        if (ticketIds.Count > 0)
            tickets = await context.Ticket.AsNoTracking()
                .Where(x => ticketIds.Contains(x.Id))
                .Select(x => new TicketRow(x.Id, x.CandidateId, x.Candidate!.FirstName, x.Candidate!.LastName, x.Job!.Title))
                .ToListAsync();

        return new MessageDisplayContext
        {
            Parties = parties.ToDictionary(x => x.Id),
            Staff = staff.ToDictionary(x => x.UserId),
            // Ordered newest first, so the first row per email is the newest Candidate record.
            CandidateNamesByEmail = candidates
                .GroupBy(x => x.Email)
                .ToDictionary(x => x.Key, x => $"{x.First().FirstName} {x.First().LastName}".Trim()),
            Tickets = tickets.ToDictionary(x => x.TicketId),
            ExposeCandidateId = exposeCandidateId,
        };
    }
}
