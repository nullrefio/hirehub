using Nullref.HireHub.Services.Core.Features.CandidateHub.Models;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Utilities;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Integration.Services;

public interface IIntegrationApplicationViewBuilder
{
    /// <summary>Builds the client's view of these tickets, in the given order. Only tickets owned by
    /// <paramref name="clientId"/> that have an application reference of that client are described; anything else is
    /// skipped, so a caller cannot leak another client's ticket by passing it in.</summary>
    Task<List<IntegrationApplicationModel>> Build(Guid clientId, IReadOnlyCollection<TenantDataContext.Entity.Ticket> tickets);
}

/// <summary>
/// Turns tickets into <see cref="IntegrationApplicationModel"/> (Chunk 46e, INTEGRATION-API-SPEC.md 6.5) for the application
/// endpoints and for <c>GET /candidates/{externalId}</c>. What a candidate may be told comes from the same
/// <see cref="CandidateFacingStatusBuilder"/> as the portal and the candidate hub, so the three cannot disagree. Plain lookup
/// service: no CQRS attributes, never reachable from a controller directly.
/// </summary>
[ScopedLifetime]
public class IntegrationApplicationViewBuilder(IServiceConfiguration serviceConfiguration, IIntegrationCareerSiteLinks careerSiteLinks)
    : ServiceBase(serviceConfiguration), IIntegrationApplicationViewBuilder
{
    public async Task<List<IntegrationApplicationModel>> Build(Guid clientId, IReadOnlyCollection<TenantDataContext.Entity.Ticket> tickets)
    {
        var owned = tickets.Where(x => x.IntegrationClientId == clientId).ToList();
        if (owned.Count == 0)
            return [];

        var ticketIds = owned.Select(x => x.Id).ToList();
        var candidateIds = owned.Select(x => x.CandidateId).Distinct().ToList();
        var jobIds = owned.Select(x => x.JobId).Distinct().ToList();
        var stageIds = owned.Select(x => x.CurrentStageId).Distinct().ToList();

        var applicationIds = (await TenantContext.ExternalReference.AsNoTracking()
                .Where(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.Application && ticketIds.Contains(x.LocalId))
                .Select(x => new { x.LocalId, x.ExternalId })
                .ToListAsync())
            .ToDictionary(x => x.LocalId, x => x.ExternalId);

        // A person can hold several references of one client (two of its ids for one email); the oldest is the stable choice.
        var candidateExternalIds = (await TenantContext.ExternalReference.AsNoTracking()
                .Where(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.Candidate && candidateIds.Contains(x.LocalId))
                .OrderBy(x => x.CreatedTimestamp).ThenBy(x => x.ExternalId)
                .Select(x => new { x.LocalId, x.ExternalId })
                .ToListAsync())
            .GroupBy(x => x.LocalId)
            .ToDictionary(g => g.Key, g => g.First().ExternalId);

        // The assignee, as the client's own user id (M20): only a user this client linked is named.
        var assigneeIds = owned.Where(x => x.AssignedToUserId.HasValue).Select(x => x.AssignedToUserId!.Value).Distinct().ToList();
        var assigneeExternalIds = assigneeIds.Count == 0
            ? []
            : (await TenantContext.ExternalReference.AsNoTracking()
                    .Where(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.User && assigneeIds.Contains(x.LocalId))
                    .Select(x => new { x.LocalId, x.ExternalId })
                    .ToListAsync())
                .ToDictionary(x => x.LocalId, x => x.ExternalId);

        var jobs = await TenantContext.Job.AsNoTracking()
            .Where(x => jobIds.Contains(x.Id))
            .Select(x => new { x.Id, x.IntegrationClientId, x.ExternalId })
            .ToDictionaryAsync(x => x.Id);
        var stages = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => stageIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id);

        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        var statuses = await CandidateFacingStatusBuilder.Build(TenantContext, owned, company?.ShowOutcomeReasonToCandidates ?? false);
        var siteUrl = await careerSiteLinks.GetSiteUrl();

        var now = DateTime.UtcNow;
        var slotOffers = await CandidatePendingActions.OpenSlotOffers(TenantContext, ticketIds, now);
        var offers = await CandidatePendingActions.ExtendedOffers(TenantContext, ticketIds);

        var result = new List<IntegrationApplicationModel>(owned.Count);
        foreach (var ticket in owned)
        {
            // No application reference (never happens for a ticket the API created) or a job/stage that is gone: cannot be described.
            if (!applicationIds.TryGetValue(ticket.Id, out var externalId)
                || !statuses.TryGetValue(ticket.Id, out var status)
                || !stages.TryGetValue(ticket.CurrentStageId, out var stage)
                || !jobs.TryGetValue(ticket.JobId, out var job))
            {
                continue;
            }

            var ownJob = job.IntegrationClientId == clientId;
            var live = stage.Kind is StageKindConstants.Active or StageKindConstants.OnHold;

            // Nothing to act on once the application is over (hired, rejected, withdrawn).
            var pending = new List<IntegrationApplicationPendingActionModel>();
            if (live)
            {
                pending.AddRange(slotOffers.Where(x => x.TicketId == ticket.Id).Select(x => new IntegrationApplicationPendingActionModel
                {
                    Kind = CandidatePendingActionKindConstants.ScheduleInterview,
                    Url = siteUrl == null ? null : $"{siteUrl}/scheduling/{x.Token}",
                    ExpiresAt = x.ExpiresAt.AsUtc(),
                }));
                pending.AddRange(offers.Where(x => x.TicketId == ticket.Id).Select(x => new IntegrationApplicationPendingActionModel
                {
                    Kind = CandidatePendingActionKindConstants.RespondToOffer,
                    Url = siteUrl == null ? null : $"{siteUrl}/offers/{x.Token}",
                }));
            }

            result.Add(new IntegrationApplicationModel
            {
                Id = ticket.Id,
                ExternalId = externalId,
                CandidateExternalId = candidateExternalIds.GetValueOrDefault(ticket.CandidateId),
                ExternalAssigneeUserId = ticket.AssignedToUserId.HasValue ? assigneeExternalIds.GetValueOrDefault(ticket.AssignedToUserId.Value) : null,
                JobExternalId = ownJob ? job.ExternalId : null,
                PostingId = ownJob ? null : job.Id,
                Status = IntegrationApplicationStatusMapper.Map(stage.Kind, stage.Milestone),
                StageLabel = status.StageLabel,
                StageKind = stage.Kind,
                Milestone = stage.Milestone,
                EnteredStageAt = IntegrationTime.ToStoredPrecision(ticket.CurrentStageEnteredAt).AsUtc(),
                AppliedAt = IntegrationTime.ToStoredPrecision(ticket.ExternalSubmission?.SubmittedAt ?? ticket.CreatedTimestamp).AsUtc(),
                OutcomeReason = status.OutcomeReasonName,
                PendingActions = pending,
                PortalUrl = siteUrl == null ? null : $"{siteUrl}/portal/{ticket.PortalToken}",
                UpdatedAt = IntegrationTime.ToStoredPrecision(ticket.ModifiedTimestamp).AsUtc(),
            });
        }

        return result;
    }
}
