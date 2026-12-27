using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Automation.Utilities;

/// <summary>
/// Which hires the <see cref="AutomationTriggerKindConstants.AssignmentEndingInDays"/> trigger (Chunk 54c) is due for. One definition shared by the polling job (who to fire for) and the trigger service (the batch cap),
/// so the two can never disagree. An assignment is due when it is <b>Active</b> today (never ended early or cancelled, started, last day today or later) and its last day is at most <c>days</c> days away, so a rule for 21 days
/// also catches an assignment that is already inside the window when the rule is created. Ending early or an extension that moves the end beyond the window takes it out again. The firing itself is once per rule and ticket (see
/// <c>AutomationTriggerService.FireOne</c>). The ticket is the one the clinician was hired on, which is what the rule's actions (an e-mail to the candidate, a note, a tag) work on.
/// </summary>
public static class AssignmentEndingTrigger
{
    /// <summary>The ids of the hired tickets whose assignment is due for a rule with <paramref name="days"/> days, narrowed to one job when <paramref name="jobId"/> is given. Soft-deleted tickets are left out.</summary>
    public static IQueryable<Guid> EligibleTicketIds(TenantDataContextType context, int days, Guid? jobId, DateOnly today)
    {
        var latestEnd = today.AddDays(days);
        return context.Assignment.AsNoTracking()
            .Where(a => a.Status == null && a.StartDate <= today && a.EndDate >= today && a.EndDate <= latestEnd)
            .Where(a => jobId == null || a.JobId == jobId)
            .Join(context.Ticket.AsNoTracking(), a => a.TicketId, t => t.Id, (a, t) => t.Id);
    }
}
