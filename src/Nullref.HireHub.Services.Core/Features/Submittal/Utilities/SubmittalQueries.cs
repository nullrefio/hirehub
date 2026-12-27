using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Submittal.Utilities;

/// <summary>The query halves of the 58b rules, shared by the Submittals list, the client Summary, My Desk and the SubmittalAwaitingFeedback automation trigger, so none of them can disagree about who is "awaiting".</summary>
public static class SubmittalQueries
{
    /// <summary>The company's no-reply window in hours (<c>Company.SubmittalFeedbackHours</c>); the default when the tenant has no Company row. One query.</summary>
    public static async Task<int> FeedbackHours(TenantDataContextType context)
    {
        var rows = await context.Company.AsNoTracking().Select(x => x.SubmittalFeedbackHours).Take(1).ToListAsync();
        return rows.Count == 0 ? SubmittalRules.DefaultFeedbackHours : rows[0];
    }

    /// <summary>Submittals still waiting for the client: Sent or Client reviewing, any age.</summary>
    public static IQueryable<TenantEntity.Submittal> Awaiting(IQueryable<TenantEntity.Submittal> submittals)
        => submittals.Where(s => s.Status == SubmittalStatusConstants.Sent || s.Status == SubmittalStatusConstants.ClientReviewing);

    /// <summary>Waiting submittals sent more than <paramref name="feedbackHours"/> hours before <paramref name="nowUtc"/> (the same rule as <see cref="SubmittalRules.IsNoReply"/>).</summary>
    public static IQueryable<TenantEntity.Submittal> NoReply(IQueryable<TenantEntity.Submittal> submittals, DateTime nowUtc, int feedbackHours)
    {
        var cutoff = SubmittalRules.NoReplyCutoff(nowUtc, feedbackHours);
        return Awaiting(submittals).Where(s => s.SubmittedAt < cutoff);
    }

    /// <summary>The tickets that are the caller's and that they may see: assigned to them, or on a job they run (recruiter, or a Recruiter or Coordinator job role). Shared by My Desk and the "Mine" filter of the Submittals list.</summary>
    public static IQueryable<TenantEntity.Ticket> MyTickets(TenantDataContextType context, TicketVisibility visibility, Guid userId)
    {
        var runJobIds = context.JobRoleActor.AsNoTracking()
            .Where(x => x.UserId == userId && (x.JobRole == JobRoleConstants.Recruiter || x.JobRole == JobRoleConstants.Coordinator))
            .Select(x => x.JobId);

        return visibility.Apply(context.Ticket.AsNoTracking())
            .Where(t => t.AssignedToUserId == userId || t.Job!.RecruiterUserId == userId || runJobIds.Contains(t.JobId));
    }
}
