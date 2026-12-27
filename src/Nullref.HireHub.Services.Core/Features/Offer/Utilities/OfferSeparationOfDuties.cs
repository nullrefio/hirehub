using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Offer.Utilities;

/// <summary>The offer approval separation-of-duties rule (TIER0-CHUNK11B-SPEC.md Decision 5), in one place so the in-app
/// Approve, the email action links (Chunk 51) and the choice of who gets an approval email cannot drift apart.</summary>
public static class OfferSeparationOfDuties
{
    /// <summary>True when <paramref name="userId"/> submitted any scorecard on <paramref name="ticketId"/> (joined through
    /// InterviewKit to InterviewPanel): such a person may not approve that ticket's offer.</summary>
    public static Task<bool> HasScorecardConflict(TenantDataContextType context, Guid userId, Guid ticketId)
        => context.ScorecardSubmission.AsNoTracking()
            .Where(submission => submission.InterviewerUserId == userId)
            .Join(context.InterviewKit.AsNoTracking(), submission => submission.InterviewKitId, kit => kit.Id, (submission, kit) => kit)
            .Join(context.InterviewPanel.AsNoTracking(), kit => kit.InterviewPanelId, panel => panel.Id, (kit, panel) => panel)
            .AnyAsync(panel => panel.TicketId == ticketId);
}
