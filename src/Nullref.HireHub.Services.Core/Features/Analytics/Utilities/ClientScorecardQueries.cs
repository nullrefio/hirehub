using Nullref.HireHub.Services.Core.Features.Desk.Utilities;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>
/// The reads behind the client scorecard (Chunk 65a). A fixed number of queries whatever the data (about a dozen: submittals in the window, first-ever submittal per ticket, interview and start transitions, the answered-with-interview and had-a-submittal ticket ids,
/// opening closes, <see cref="SpeedToSubmitQueries"/>, <see cref="ExtensionRateQueries"/>, the two spread loads and the live assignments); only the speed-to-submit submittals read is chunked by 1000 job ids. The agency row needs every client, so even the single-client
/// endpoint loads once for all clients and filters in memory (<see cref="ClientScorecardRules.Build"/>). Static over the tenant context so no service needs a new constructor parameter.
/// The caller passes the tickets, openings and jobs it may see (confidential-job rule already applied) and has checked ViewRates before passing <c>withMoney</c>: this reads rates.
/// </summary>
public static class ClientScorecardQueries
{
    public static async Task<ScorecardFacts> Load(
        TenantDataContextType context,
        IQueryable<TenantEntity.Ticket> visibleTickets,
        IQueryable<TenantEntity.Opening> visibleOpenings,
        IQueryable<TenantEntity.Job> visibleJobs,
        DateOnly loadFrom,
        DateOnly to,
        DateOnly today,
        bool withMoney)
    {
        var start = StageFlowReplay.StartOfDayUtc(loadFrom);
        var end = StageFlowReplay.StartOfDayUtc(to.AddDays(1));

        // Submittals sent in the window, with the client of their job's facility.
        var submittalRows = await context.Submittal.AsNoTracking()
            .Where(x => x.SubmittedAt >= start && x.SubmittedAt < end)
            .Join(visibleTickets, x => x.TicketId, t => t.Id, (x, t) => new
            {
                x.Id,
                x.TicketId,
                x.SubmittedAt,
                x.ClientRespondedAt,
                x.Status,
                ClientId = t.Job!.FacilityId != null ? t.Job.ClientFacility!.ClientId : (Guid?)null,
            })
            .ToListAsync();
        var submittals = submittalRows
            .Select(x => new ScorecardSubmittal(x.Id, x.TicketId, x.ClientId, x.SubmittedAt, x.ClientRespondedAt, x.Status))
            .ToList();

        // The cohort: tickets whose first-ever submittal is in the window.
        var firstRows = await context.Submittal.AsNoTracking()
            .Join(visibleTickets, x => x.TicketId, t => t.Id, (x, t) => new
            {
                x.TicketId,
                x.SubmittedAt,
                ClientId = t.Job!.FacilityId != null ? t.Job.ClientFacility!.ClientId : (Guid?)null,
            })
            .GroupBy(x => new { x.TicketId, x.ClientId })
            .Select(g => new { g.Key.TicketId, g.Key.ClientId, First = g.Min(y => y.SubmittedAt) })
            .Where(x => x.First >= start && x.First < end)
            .ToListAsync();
        var cohortIds = firstRows.Select(x => x.TicketId).ToList();

        var transitions = context.TicketStageTransition.AsNoTracking();
        var stages = context.PipelineStage.AsNoTracking();

        // Interview and start transitions of the cohort at or after the window start; the rule keeps the first one at or after each ticket's first submittal.
        var interviewRows = await DeskRules.StepReached(transitions, stages, DeskMetricConstants.Interviews)
            .Where(x => cohortIds.Contains(x.TicketId) && x.OccurredAt >= start)
            .Select(x => new { x.TicketId, x.OccurredAt })
            .ToListAsync();
        var cohortStartRows = await DeskRules.StepReached(transitions, stages, DeskMetricConstants.Starts)
            .Where(x => cohortIds.Contains(x.TicketId) && x.OccurredAt >= start)
            .Select(x => new { x.TicketId, x.OccurredAt })
            .ToListAsync();
        var askedForInterview = (await context.Submittal.AsNoTracking()
            .Where(x => cohortIds.Contains(x.TicketId) && (x.Status == SubmittalStatusConstants.InterviewRequested || x.Status == SubmittalStatusConstants.Accepted))
            .Select(x => x.TicketId)
            .Distinct()
            .ToListAsync()).ToHashSet();

        var interviewsByTicket = interviewRows.GroupBy(x => x.TicketId).ToDictionary(g => g.Key, g => g.Select(x => x.OccurredAt).OrderBy(x => x).ToList());
        var startsByTicket = cohortStartRows.GroupBy(x => x.TicketId).ToDictionary(g => g.Key, g => g.Select(x => x.OccurredAt).OrderBy(x => x).ToList());
        DateTime? FirstAtOrAfter(Dictionary<Guid, List<DateTime>> map, Guid ticketId, DateTime moment)
            => map.TryGetValue(ticketId, out var list) ? list.Cast<DateTime?>().FirstOrDefault(x => x >= moment) : null;

        var tickets = firstRows
            .Select(x => new ScorecardTicket(x.TicketId, x.ClientId, x.First, FirstAtOrAfter(interviewsByTicket, x.TicketId, x.First), askedForInterview.Contains(x.TicketId), FirstAtOrAfter(startsByTicket, x.TicketId, x.First)))
            .ToList();

        // Starts: a ticket's first-ever entry into the Starts step, kept when it falls in the window.
        var visibleTicketIds = visibleTickets.Select(x => x.Id);
        var startFirsts = await DeskRules.StepReached(transitions, stages, DeskMetricConstants.Starts)
            .Where(x => visibleTicketIds.Contains(x.TicketId))
            .GroupBy(x => x.TicketId)
            .Select(g => new { TicketId = g.Key, At = g.Min(y => y.OccurredAt) })
            .Where(x => x.At >= start && x.At < end)
            .ToListAsync();
        var startIds = startFirsts.Select(x => x.TicketId).ToList();
        var startClients = await visibleTickets.Where(t => startIds.Contains(t.Id))
            .Select(t => new { t.Id, ClientId = t.Job!.FacilityId != null ? t.Job.ClientFacility!.ClientId : (Guid?)null })
            .ToDictionaryAsync(x => x.Id, x => x.ClientId);
        var hadSubmittal = (await context.Submittal.AsNoTracking().Where(x => startIds.Contains(x.TicketId)).Select(x => x.TicketId).Distinct().ToListAsync()).ToHashSet();
        var starts = startFirsts
            .Select(x => new ScorecardStart(x.TicketId, startClients.GetValueOrDefault(x.TicketId), x.At, hadSubmittal.Contains(x.TicketId)))
            .ToList();

        // Opening closes: only an effective close counts (a reopened opening's stale close does not).
        var closeRows = await visibleOpenings
            .Where(x => x.ClosedAt >= start && x.ClosedAt < end)
            .Select(x => new { x.Id, x.OpenedAt, x.ClosedAt, Filled = x.FilledByTicketId != null, ClientId = x.Job!.FacilityId != null ? x.Job.ClientFacility!.ClientId : (Guid?)null })
            .ToListAsync();
        var closes = closeRows
            .Select(x => (Row: x, Close: OpeningsFlowRules.EffectiveClose(new FlowOpening(x.OpenedAt, x.ClosedAt, x.Filled))))
            .Where(x => x.Close != null)
            .Select(x => new ScorecardClose(x.Row.Id, x.Row.ClientId, x.Close!.Value, x.Row.Filled))
            .ToList();

        var speed = (await SpeedToSubmitQueries.Load(context, visibleOpenings, visibleJobs, loadFrom, to)).Samples();
        var endings = await ExtensionRateQueries.Load(context, visibleTickets, today);

        // Money (only with ViewRates): the assignments that ran in the window, plus those of the tickets that started in it (their whole contract counts for GP per start).
        List<SpreadSource>? money = null;
        var assignmentsByStartedTicket = new Dictionary<Guid, List<Guid>>();
        if (withMoney)
        {
            var ranIn = await SpreadQueries.Load(context, visibleTickets, loadFrom, to);
            money = [.. ranIn];
            if (startIds.Count > 0)
            {
                var pairs = await context.Assignment.AsNoTracking()
                    .Where(a => startIds.Contains(a.TicketId) && a.Status != AssignmentStatusConstants.Cancelled)
                    .Select(a => new { a.Id, a.TicketId })
                    .ToListAsync();
                foreach (var group in pairs.GroupBy(x => x.TicketId))
                    assignmentsByStartedTicket[group.Key] = group.Select(x => x.Id).ToList();

                var known = money.Select(x => x.Assignment.Id).ToHashSet();
                var whole = await SpreadQueries.Load(context, visibleTickets.Where(t => startIds.Contains(t.Id)), DateOnly.MinValue, DateOnly.MaxValue);
                money.AddRange(whole.Where(x => !known.Contains(x.Assignment.Id)));
            }
        }

        // Clinicians on a live assignment today, per client and across the agency (each clinician once).
        var live = await context.Assignment.AsNoTracking()
            .Where(a => a.Status == null && a.StartDate <= today && a.EndDate >= today)
            .Join(visibleTickets, a => a.TicketId, t => t.Id, (a, _) => new { a.CandidateId, ClientId = a.FacilityId != null ? a.ClientFacility!.ClientId : (Guid?)null })
            .ToListAsync();
        var activeHeads = live
            .GroupBy(x => x.ClientId ?? Guid.Empty)
            .ToDictionary(g => g.Key, g => g.Select(x => x.CandidateId).Distinct().Count());

        return new ScorecardFacts(submittals, tickets, starts, closes, speed, endings, money, assignmentsByStartedTicket, activeHeads, live.Select(x => x.CandidateId).Distinct().Count());
    }
}
