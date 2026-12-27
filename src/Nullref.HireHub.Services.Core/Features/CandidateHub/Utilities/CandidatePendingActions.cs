using Nullref.HireHub.Services.Core.Features.CandidateHub.Models;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.CandidateHub.Utilities;

/// <summary>
/// What a candidate can act on right now: the ONE definition of "pending action", shared by the candidate hub (CandidateHubService),
/// the IntegrationApi application view (IntegrationApplicationViewBuilder) and the staff board's "candidate's move" signal
/// (BoardSignalsService, Chunk 52a). Extracted from the first two, which each carried a copy of these two queries.
///
/// ScheduleInterview: an InterviewSlotOffer that is Open and has not expired (ExpiresAt is compared with the clock passed in, since
/// "Expired" is never stored). RespondToOffer: an Offer that is Extended and still has its token. ScheduleInterview is listed first.
/// Each query is one round trip whatever the number of tickets.
/// </summary>
internal static class CandidatePendingActions
{
    /// <summary>What a pending slot offer needs: the ticket, the opaque token of the public scheduling page, when it lapses, and the offer's own id (what the mobile app opens it by; the token never leaves the web flows).</summary>
    public sealed record SlotOfferRef(Guid TicketId, string Token, DateTime ExpiresAt, Guid Id);

    /// <summary>What a pending offer needs: the ticket and the opaque token of the public offer page. Deliberately nothing else: the
    /// compensation amount and the rendered letter are never read.</summary>
    public sealed record ExtendedOfferRef(Guid TicketId, string Token, Guid Id);

    /// <summary>Open, unexpired slot offers for the tickets, earliest expiry first.</summary>
    public static Task<List<SlotOfferRef>> OpenSlotOffers(TenantDataContextType context, IReadOnlyCollection<Guid> ticketIds, DateTime nowUtc)
        => context.InterviewSlotOffer.AsNoTracking()
            .Where(x => ticketIds.Contains(x.TicketId) && x.Status == InterviewSlotOfferStatusConstants.Open && x.ExpiresAt > nowUtc)
            .OrderBy(x => x.ExpiresAt)
            .Select(x => new SlotOfferRef(x.TicketId, x.Token, x.ExpiresAt, x.Id))
            .ToListAsync();

    /// <summary>Extended offers that carry a token, for the tickets, oldest extension first.</summary>
    public static Task<List<ExtendedOfferRef>> ExtendedOffers(TenantDataContextType context, IReadOnlyCollection<Guid> ticketIds)
        => context.Offer.AsNoTracking()
            .Where(x => ticketIds.Contains(x.TicketId) && x.Status == OfferStatusConstants.Extended && x.Token != null && x.Token != string.Empty)
            .OrderBy(x => x.ExtendedAt)
            .Select(x => new ExtendedOfferRef(x.TicketId, x.Token!, x.Id))
            .ToListAsync();

    /// <summary>The candidate's next move on one ticket, or null when there is none: ScheduleInterview wins over RespondToOffer, the
    /// order the hub lists them in.</summary>
    public static CandidatePendingActionKindConstants? NextKind(bool hasOpenSlotOffer, bool hasExtendedOffer)
        => hasOpenSlotOffer
            ? CandidatePendingActionKindConstants.ScheduleInterview
            : hasExtendedOffer ? CandidatePendingActionKindConstants.RespondToOffer : null;
}
