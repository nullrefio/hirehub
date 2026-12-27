using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Automation.Utilities;

/// <summary>
/// Which tickets the <see cref="AutomationTriggerKindConstants.SubmittalAwaitingFeedback"/> trigger (Chunk 58b) is due for. One definition shared by the polling job (who to fire for) and the trigger service (the batch cap and
/// the once-per-submittal check). A ticket is due when it has a submittal that is still waiting for the client (Sent or Client reviewing) and was sent more than <c>Company.SubmittalFeedbackHours</c> hours ago, the same "No reply"
/// rule as the Submittals list (<see cref="SubmittalQueries.NoReply"/>). The firing itself is once per rule and submittal: a run of the rule at or after the time the (latest) waiting submittal was sent is the answer, so a
/// resubmission, which is a new submittal, can fire again.
/// </summary>
public static class SubmittalAwaitingTrigger
{
    /// <summary>The ids of the tickets that are due, narrowed to one job when <paramref name="jobId"/> is given. Soft-deleted tickets are left out by the ticket query itself.</summary>
    public static IQueryable<Guid> EligibleTicketIds(TenantDataContextType context, int feedbackHours, Guid? jobId, DateTime nowUtc)
    {
        var late = SubmittalQueries.NoReply(context.Submittal.AsNoTracking(), nowUtc, feedbackHours);
        return context.Ticket.AsNoTracking()
            .Where(t => jobId == null || t.JobId == jobId)
            .Where(t => late.Any(s => s.TicketId == t.Id))
            .Select(t => t.Id);
    }

    /// <summary>When the newest still-waiting submittal of the ticket was sent, or null when nothing is waiting any more (the client answered, or it was withdrawn).</summary>
    public static async Task<DateTime?> LatestWaitingSentAt(TenantDataContextType context, Guid ticketId)
        => await SubmittalQueries.Awaiting(context.Submittal.AsNoTracking())
            .Where(s => s.TicketId == ticketId)
            .Select(s => (DateTime?)s.SubmittedAt)
            .MaxAsync();
}
