using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

public interface ICredentialReadinessService
{
    /// <summary>The readiness of each ticket whose job has at least one required credential, keyed by ticket id (tickets without one are absent). No permission check:
    /// the caller must already know the viewer may see these tickets (the board signals and the workflow check do). Two or three queries however many tickets.</summary>
    Task<Dictionary<Guid, CredentialReadinessModel>> ForTickets(IReadOnlyCollection<Guid> ticketIds);

    /// <summary>The same for tickets whose facts the caller already loaded (no ticket query), with the clock passed in so the date rules are testable.</summary>
    Task<Dictionary<Guid, CredentialReadinessModel>> ForTickets(IReadOnlyCollection<ReadinessTicket> tickets, DateOnly today);

    /// <summary>The ticket drawer's "Credentials for this job" checklist: every requirement of the ticket's job (nice-to-have ones too, uncounted) with its verdict and the
    /// dates it was judged against. A ticket the caller may not see (job-scoped access, a confidential job) is a 404, as for the ticket itself.</summary>
    [QueryMethod]
    Task<TicketCredentialChecklistModel> GetChecklist(Guid ticketId);
}

/// <summary>
/// Chunk 53a (PLACEMENT-INSIGHTS-PLAN.md): "which of the job's required credentials is this candidate ready for?", for the board card's pill, the move warning, the optional
/// block on moving into an Offer stage and the ticket drawer's checklist. The rule itself is <see cref="CredentialReadinessRules"/> and the batched reads are
/// <see cref="CredentialReadinessEngine"/>; this class adds the ticket lookup and the visibility rule. It never reads a document, number or file.
/// </summary>
[ScopedLifetime]
public class CredentialReadinessService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService)
    : ServiceBase(serviceConfiguration), ICredentialReadinessService
{
    public async Task<Dictionary<Guid, CredentialReadinessModel>> ForTickets(IReadOnlyCollection<Guid> ticketIds)
    {
        var ids = ticketIds.Distinct().ToList();
        if (ids.Count == 0)
            return [];

        var tickets = await LoadTickets(TenantContext.Ticket.AsNoTracking().Where(x => ids.Contains(x.Id)));
        return await ForTickets(tickets, CredentialMapping.TodayUtc());
    }

    public Task<Dictionary<Guid, CredentialReadinessModel>> ForTickets(IReadOnlyCollection<ReadinessTicket> tickets, DateOnly today)
        => CredentialReadinessEngine.ForTickets(TenantContext, tickets, today);

    public async Task<TicketCredentialChecklistModel> GetChecklist(Guid ticketId)
    {
        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, UserContextService.UserId);
        var tickets = await LoadTickets(visibility.Apply(TenantContext.Ticket.AsNoTracking()).Where(x => x.Id == ticketId));
        var ticket = tickets.FirstOrDefault() ?? throw new KeyNotFoundException($"{nameof(GetChecklist)}: ticket {ticketId} was not found.");

        var today = CredentialMapping.TodayUtc();
        var checkDate = CredentialReadinessRules.CheckDate(ticket.JobStartDate, today);
        var evaluated = await CredentialReadinessEngine.Evaluate(TenantContext, [ticket], today, includeOptional: true);
        var requirements = evaluated.GetValueOrDefault(ticket.TicketId) ?? [];
        var summary = CredentialReadinessEngine.ToModel(requirements);

        return new TicketCredentialChecklistModel
        {
            TicketId = ticketId,
            Required = summary.Required,
            Satisfied = summary.Satisfied,
            CheckedOn = checkDate,
            JobEndsOn = CredentialReadinessRules.JobEnd(checkDate, ticket.JobDurationWeeks),
            Items = requirements
                .Select(x => new CredentialReadinessItemModel
                {
                    TypeId = x.TypeId,
                    Name = x.Name,
                    IsRequired = x.IsRequired,
                    IsReady = x.Verdict.Reason == null,
                    Reason = x.Verdict.Reason,
                    ExpiresOn = x.Verdict.ExpiresOn,
                    Source = x.Source,
                })
                .ToList(),
        };
    }

    private static async Task<List<ReadinessTicket>> LoadTickets(IQueryable<TenantDataContext.Entity.Ticket> tickets)
        => await tickets
            .Select(x => new ReadinessTicket
            {
                TicketId = x.Id,
                JobId = x.JobId,
                CandidateEmail = x.Candidate!.Email,
                JobStartDate = x.Job!.StartDate,
                JobDurationWeeks = x.Job!.DurationWeeks,
            })
            .ToListAsync();
}
