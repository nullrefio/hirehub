using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Queue.Utilities;

/// <summary>The query halves of the queue rules that another page reuses, so the page and the queue cannot disagree (the 58b pattern in <c>SubmittalQueries</c>).</summary>
public static class QueueQueries
{
    /// <summary>The "Interviews not scheduled" rule (Chunk 60b, reused by the Calendar's Unscheduled panel in Chunk 61): among <paramref name="tickets"/>, an Active-stage ticket whose stage has the Interview or Onsite milestone, with no
    /// Scheduled panel starting after <paramref name="nowUtc"/> and no Open slot offer that has not expired. A past panel does not count as scheduled.</summary>
    public static IQueryable<TenantEntity.Ticket> InterviewsNotScheduled(TenantDataContextType context, IQueryable<TenantEntity.Ticket> tickets, DateTime nowUtc)
        => tickets.Where(t => t.CurrentStage!.Kind == StageKindConstants.Active
            && (t.CurrentStage.Milestone == StageMilestoneConstants.Interview || t.CurrentStage.Milestone == StageMilestoneConstants.Onsite)
            && !context.InterviewPanel.Any(p => p.TicketId == t.Id && p.Status == InterviewPanelStatusConstants.Scheduled && p.ScheduledStart > nowUtc)
            && !context.InterviewSlotOffer.Any(o => o.TicketId == t.Id && o.Status == InterviewSlotOfferStatusConstants.Open && o.ExpiresAt > nowUtc));
}
