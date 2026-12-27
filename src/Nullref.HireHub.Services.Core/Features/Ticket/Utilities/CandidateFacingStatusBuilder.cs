using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

/// <summary>What a candidate may be told about one of their tickets. The single place these rules
/// live, shared by the anonymous portal (TicketService.GetPublicStatus) and the candidate hub
/// (CandidateHubService) so the two can never disagree about what a candidate is allowed to see
/// (CANDIDATE-HUB-PLAN.md §2.5).</summary>
internal sealed record CandidateFacingStatus(
    string JobTitle,
    string StageLabel,
    StageKindConstants StageKind,
    string? ContactName,
    string? ContactEmail,
    string? OutcomeReasonName);

/// <summary>
/// Builds <see cref="CandidateFacingStatus"/> for a batch of tickets (the portal passes a batch of
/// one). The rules, unchanged from the original TicketService.GetPublicStatus
/// (TIER0-CHUNK13-SPEC.md §0 Decisions 1/7/8/9): the stage label is PipelineStage.CandidateFacingName
/// or the Kind-based fallback; the contact comes from Ticket.AssignedToUserId and is omitted (never
/// replaced by a company-wide fallback) when there is none; OutcomeReason.Name is exposed only when
/// the current stage is Rejected/Withdrawn-kind AND Company.ShowOutcomeReasonToCandidates is true,
/// matched to the specific TicketStageTransition that moved the ticket into its current stage
/// (TicketId + ToStageId == CurrentStageId, most recent OccurredAt), not any OutcomeReasonId ever
/// recorded for the ticket.
/// </summary>
internal static class CandidateFacingStatusBuilder
{
    /// <summary>Returns one entry per ticket whose job and current stage still exist. A ticket
    /// missing either is simply absent from the result; the caller decides whether that is a
    /// not-found (portal) or a skipped row (hub).</summary>
    public static async Task<Dictionary<Guid, CandidateFacingStatus>> Build(
        TenantDataContextType context,
        IReadOnlyCollection<TenantDataContext.Entity.Ticket> tickets,
        bool showOutcomeReasonToCandidates)
    {
        var result = new Dictionary<Guid, CandidateFacingStatus>();
        if (tickets.Count == 0)
            return result;

        var jobIds = tickets.Select(x => x.JobId).Distinct().ToList();
        var stageIds = tickets.Select(x => x.CurrentStageId).Distinct().ToList();
        var assigneeIds = tickets.Where(x => x.AssignedToUserId != null).Select(x => x.AssignedToUserId!.Value).Distinct().ToList();

        var jobs = await context.Job.AsNoTracking()
            .Where(x => jobIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id);
        var stages = await context.PipelineStage.AsNoTracking()
            .Where(x => stageIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id);
        var assignees = assigneeIds.Count == 0
            ? []
            : await context.UserAccount.AsNoTracking()
                .Where(x => assigneeIds.Contains(x.UserId))
                .ToDictionaryAsync(x => x.UserId);

        var reasonNames = showOutcomeReasonToCandidates
            ? await LoadOutcomeReasonNames(context, tickets, stages)
            : [];

        foreach (var ticket in tickets)
        {
            if (!jobs.TryGetValue(ticket.JobId, out var job) || !stages.TryGetValue(ticket.CurrentStageId, out var stage))
                continue;

            string? contactName = null;
            string? contactEmail = null;
            if (ticket.AssignedToUserId != null && assignees.TryGetValue(ticket.AssignedToUserId.Value, out var assignee))
            {
                contactName = assignee.FullName;
                contactEmail = assignee.Email;
            }

            reasonNames.TryGetValue(ticket.Id, out var outcomeReasonName);

            result[ticket.Id] = new CandidateFacingStatus(
                job.Title,
                ResolveStageLabel(stage),
                stage.Kind,
                contactName,
                contactEmail,
                outcomeReasonName);
        }

        return result;
    }

    /// <summary>TIER0-CHUNK13-SPEC.md §0 Decision 9's small, hardcoded Kind-based fallback —
    /// used only when PipelineStage.CandidateFacingName is null. Not a second configurable text
    /// field: the tenant can always set CandidateFacingName explicitly instead.</summary>
    public static string ResolveStageLabel(TenantDataContext.Entity.PipelineStage stage)
    {
        if (!string.IsNullOrEmpty(stage.CandidateFacingName))
            return stage.CandidateFacingName;

        return stage.Kind switch
        {
            StageKindConstants.Active => "In Progress",
            StageKindConstants.Hired => "Hired",
            StageKindConstants.Rejected => "Not Moving Forward",
            StageKindConstants.Withdrawn => "Withdrawn",
            StageKindConstants.OnHold => "On Hold",
            _ => "In Progress",
        };
    }

    private static async Task<Dictionary<Guid, string>> LoadOutcomeReasonNames(
        TenantDataContextType context,
        IReadOnlyCollection<TenantDataContext.Entity.Ticket> tickets,
        Dictionary<Guid, TenantDataContext.Entity.PipelineStage> stages)
    {
        var terminalTicketIds = tickets
            .Where(x => stages.TryGetValue(x.CurrentStageId, out var stage)
                && (stage.Kind == StageKindConstants.Rejected || stage.Kind == StageKindConstants.Withdrawn))
            .Select(x => x.Id)
            .ToList();
        if (terminalTicketIds.Count == 0)
            return [];

        var transitions = await context.TicketStageTransition.AsNoTracking()
            .Where(x => terminalTicketIds.Contains(x.TicketId))
            .ToListAsync();

        var reasonIdByTicket = new Dictionary<Guid, Guid>();
        foreach (var ticket in tickets.Where(x => terminalTicketIds.Contains(x.Id)))
        {
            var transition = transitions
                .Where(x => x.TicketId == ticket.Id && x.ToStageId == ticket.CurrentStageId)
                .OrderByDescending(x => x.OccurredAt)
                .ThenByDescending(x => x.CreatedTimestamp)
                .FirstOrDefault();
            if (transition?.OutcomeReasonId != null)
                reasonIdByTicket[ticket.Id] = transition.OutcomeReasonId.Value;
        }

        var reasonIds = reasonIdByTicket.Values.Distinct().ToList();
        var reasons = reasonIds.Count == 0
            ? []
            : await context.OutcomeReason.AsNoTracking()
                .Where(x => reasonIds.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, x => x.Name);

        var names = new Dictionary<Guid, string>();
        foreach (var (ticketId, reasonId) in reasonIdByTicket)
        {
            if (reasons.TryGetValue(reasonId, out var name))
                names[ticketId] = name;
        }

        return names;
    }
}
