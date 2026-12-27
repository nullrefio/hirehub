using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Models;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

namespace Nullref.HireHub.Services.Core.Features.CandidateHub.Services;

public interface ICandidateHubService
{
    /// <summary>The signed-in candidate's profile and company branding. Throws not-found when no
    /// Candidate row in the tenant carries the session's email any more.</summary>
    [QueryMethod]
    Task<CandidateHubMeModel> GetMe();

    /// <summary>The signed-in candidate's applications across every matching Candidate row, newest
    /// first. Empty when there is no matching row.</summary>
    [QueryMethod]
    Task<ListItemsModel<CandidateApplicationModel>> GetApplications();
}

/// <summary>
/// The read-only candidate hub (CANDIDATE-HUB-PLAN.md §2.3/§2.5). The candidate is identified only by
/// <see cref="ICandidateContextService"/> (tenant + normalized email from a validated session
/// token), never by anything in the request, and the tenant schema is the ambient TenantContext
/// that CandidateContextMiddleware already pointed at the token's tenant. Candidate.Email is not
/// unique, so every Candidate row in the tenant whose lower-cased email matches belongs to the same
/// person and their tickets are merged. The candidate-facing status of each ticket comes from
/// <see cref="CandidateFacingStatusBuilder"/>, the same code the anonymous portal uses.
/// </summary>
[ScopedLifetime]
public class CandidateHubService(
    IServiceConfiguration serviceConfiguration,
    ICandidateContextService candidateContext)
    : ServiceBase(serviceConfiguration), ICandidateHubService
{
    public async Task<CandidateHubMeModel> GetMe()
    {
        var email = CurrentEmail();
        var newest = email == null
            ? null
            : await TenantContext.Candidate.AsNoTracking()
                .Where(x => x.Email != null && x.Email.ToLower() == email)
                .OrderByDescending(x => x.CreatedTimestamp)
                .FirstOrDefaultAsync();

        newest.ThrowIfNotFound(nameof(GetMe));

        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();

        return new CandidateHubMeModel
        {
            FirstName = newest!.FirstName,
            Email = email!,
            CompanyName = company?.Name ?? string.Empty,
            CompanyLogoUrl = company?.LogoUrl,
            CompanyPrimaryColorHex = company?.PrimaryColorHex,
            TenantSlug = candidateContext.Slug ?? string.Empty,
        };
    }

    public async Task<ListItemsModel<CandidateApplicationModel>> GetApplications()
    {
        var email = CurrentEmail();
        if (email == null)
            return new ListItemsModel<CandidateApplicationModel> { Items = [] };

        var candidateIds = await TenantContext.Candidate.AsNoTracking()
            .Where(x => x.Email != null && x.Email.ToLower() == email)
            .Select(x => x.Id)
            .ToListAsync();
        if (candidateIds.Count == 0)
            return new ListItemsModel<CandidateApplicationModel> { Items = [] };

        var tickets = await TenantContext.Ticket.AsNoTracking()
            .Where(x => candidateIds.Contains(x.CandidateId))
            .OrderByDescending(x => x.CreatedTimestamp)
            .ToListAsync();
        var ticketIds = tickets.Select(x => x.Id).ToList();

        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        var statuses = await CandidateFacingStatusBuilder.Build(TenantContext, tickets, company?.ShowOutcomeReasonToCandidates ?? false);

        var now = DateTime.UtcNow;
        var slotOffers = await CandidatePendingActions.OpenSlotOffers(TenantContext, ticketIds, now);
        var offers = await CandidatePendingActions.ExtendedOffers(TenantContext, ticketIds);

        var items = new List<CandidateApplicationModel>();
        foreach (var ticket in tickets)
        {
            // A ticket whose job or stage no longer exists cannot be described to the candidate.
            if (!statuses.TryGetValue(ticket.Id, out var status))
                continue;

            var pending = slotOffers
                .Where(x => x.TicketId == ticket.Id)
                .Select(x => new CandidatePendingActionModel
                {
                    Kind = CandidatePendingActionKindConstants.ScheduleInterview,
                    Token = x.Token,
                    ExpiresAt = x.ExpiresAt,
                })
                .Concat(offers
                    .Where(x => x.TicketId == ticket.Id)
                    .Select(x => new CandidatePendingActionModel
                    {
                        Kind = CandidatePendingActionKindConstants.RespondToOffer,
                        Token = x.Token!,
                    }))
                .ToList();

            items.Add(new CandidateApplicationModel
            {
                TicketId = ticket.Id,
                JobTitle = status.JobTitle,
                AppliedAt = ticket.CreatedTimestamp,
                StageLabel = status.StageLabel,
                StageKind = status.StageKind,
                EnteredStageAt = ticket.CurrentStageEnteredAt,
                ContactName = status.ContactName,
                ContactEmail = status.ContactEmail,
                OutcomeReasonName = status.OutcomeReasonName,
                PendingActions = pending,
            });
        }

        return new ListItemsModel<CandidateApplicationModel> { Items = items };
    }

    /// <summary>The session's lower-cased email, or null when there is no usable candidate identity
    /// (no session, or a session for a different tenant than the ambient one). Fails closed: null
    /// means "match nothing".</summary>
    private string? CurrentEmail()
    {
        if (!candidateContext.HasCandidate || candidateContext.TenantId != UserContextService.TenantId)
            return null;

        return candidateContext.Email!.Trim().ToLowerInvariant();
    }
}
