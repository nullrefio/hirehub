using Nullref.HireHub.Services.Core.Features.Offer.Models;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Utilities;

/// <summary>The "which pending offers are mine to decide" rule shared by the Today feed and the Approvals list, so both show the same offers.</summary>
internal static class ApprovalRules
{
    /// <summary>Narrows the web's pending-approval queue (which already applies job confidentiality and the compensation mask) to the offers
    /// <paramref name="userId"/> is expected to decide: a job with designated Approvers is decided by them only (the same narrowing as the approval
    /// notification), and nobody decides the offer of a ticket they submitted a scorecard on (separation of duties). Oldest submission first.</summary>
    public static async Task<List<PendingApprovalOfferModel>> OffersForApprover(TenantDataContextType context, Guid userId, IReadOnlyList<PendingApprovalOfferModel> pending)
    {
        if (pending.Count == 0)
            return [];

        var jobIds = pending.Select(x => x.JobId).Distinct().ToList();
        var ticketIds = pending.Select(x => x.TicketId).Distinct().ToList();

        var designated = (await context.JobRoleActor.AsNoTracking()
                .Where(x => x.JobRole == JobRoleConstants.Approver && jobIds.Contains(x.JobId))
                .Select(x => new { x.JobId, x.UserId })
                .ToListAsync())
            .ToLookup(x => x.JobId, x => x.UserId);

        var conflicts = (await context.ScorecardSubmission.AsNoTracking()
                .Where(s => s.InterviewerUserId == userId)
                .Join(context.InterviewKit.AsNoTracking(), s => s.InterviewKitId, k => k.Id, (s, k) => k.InterviewPanelId)
                .Join(context.InterviewPanel.AsNoTracking().Where(p => ticketIds.Contains(p.TicketId)), panelId => panelId, p => p.Id, (_, p) => p.TicketId)
                .Distinct()
                .ToListAsync())
            .ToHashSet();

        return pending
            .Where(x => !conflicts.Contains(x.TicketId))
            .Where(x => !designated[x.JobId].Any() || designated[x.JobId].Contains(userId))
            .OrderBy(x => x.SubmittedForApprovalAt)
            .ToList();
    }
}
