using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Models;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateMobile.Services;

public interface ICandidateOfferService
{
    /// <summary>An offer extended to the candidate (Extended, Accepted or Declined). Someone else's, or one that is not (or no longer) extended, is a 404.</summary>
    [QueryMethod]
    Task<CandidateOfferModel> Get(Guid offerId);

    /// <summary>Accepts with a typed-name e-signature (<c>SignedByName</c>, <c>SignedAt</c> stamped by the server): the token flow's <see cref="IOfferService"/> core,
    /// authorised by the candidate's session. An offer that is no longer Extended is a coded 409, someone else's a 404. The ticket's owners are notified by that core.</summary>
    [CommandMethod]
    Task<CandidateOfferModel> Accept(Guid offerId, AcceptOfferModel model);

    /// <summary>Declines, with an optional reason from the tenant's decline reasons (see <see cref="Accept"/>).</summary>
    [CommandMethod]
    Task<CandidateOfferModel> Decline(Guid offerId, DeclineOfferModel model);
}

/// <summary>The candidate app's offer screen (MOBILE-APP-PLAN.md section 6.2): reads the offer extended to the candidate and accepts or declines it, authorised by the
/// candidate's session (<see cref="CandidateOwnership"/>) instead of the emailed token. The state machine, the audit entry and the notifications live once, in
/// <see cref="OfferService"/>; this service adds only the read model.</summary>
[ScopedLifetime]
public class CandidateOfferService(
    IServiceConfiguration serviceConfiguration,
    ICandidateContextService candidateContext,
    IOfferService offerService)
    : ServiceBase(serviceConfiguration), ICandidateOfferService
{
    /// <summary>The statuses that mean "extended to the candidate" (Rescinded is deliberately not one, like the token page).</summary>
    private static readonly OfferStatusConstants[] Visible = [OfferStatusConstants.Extended, OfferStatusConstants.Accepted, OfferStatusConstants.Declined];

    public async Task<CandidateOfferModel> Get(Guid offerId)
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId);
        return await Load(offerId, email, nameof(Get));
    }

    public async Task<CandidateOfferModel> Accept(Guid offerId, AcceptOfferModel model)
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId) ?? throw new ForbiddenException();
        await offerService.AcceptForCandidate(offerId, email, model);
        return await Load(offerId, email, nameof(Accept));
    }

    public async Task<CandidateOfferModel> Decline(Guid offerId, DeclineOfferModel model)
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId) ?? throw new ForbiddenException();
        await offerService.DeclineForCandidate(offerId, email, model);
        return await Load(offerId, email, nameof(Decline));
    }

    private async Task<CandidateOfferModel> Load(Guid offerId, string? email, string methodName)
    {
        TenantEntity.Offer? offer = null;
        if (email != null)
        {
            offer = await TenantContext.Offer.AsNoTracking()
                .Where(x => x.Id == offerId && x.Ticket!.Candidate!.Email != null && x.Ticket.Candidate.Email.ToLower() == email)
                .FirstOrDefaultAsync();
        }

        if (offer == null || !Visible.Contains(offer.Status))
            throw new EntityNotFoundException(methodName);

        var jobTitle = await TenantContext.Ticket.AsNoTracking().Where(x => x.Id == offer.TicketId).Select(x => x.Job!.Title).FirstOrDefaultAsync();
        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        var reasons = offer.Status == OfferStatusConstants.Extended
            ? await TenantContext.OfferDeclineReason.AsNoTracking()
                .OrderBy(x => x.Name)
                .Select(x => new CandidateOfferDeclineReasonModel { Id = x.Id, Name = x.Name })
                .ToListAsync()
            : [];

        return new CandidateOfferModel
        {
            Id = offer.Id,
            TicketId = offer.TicketId,
            JobTitle = jobTitle ?? string.Empty,
            CompanyName = company?.Name ?? string.Empty,
            Status = offer.Status,
            RenderedSubject = offer.RenderedSubject ?? string.Empty,
            RenderedBody = offer.RenderedBody ?? string.Empty,
            CompensationAmount = offer.CompensationAmount,
            CompensationCurrency = offer.CompensationCurrency,
            StartDate = offer.StartDate,
            ExtendedAt = offer.ExtendedAt,
            SignedByName = offer.SignedByName,
            SignedAt = offer.SignedAt,
            DeclinedAt = offer.DeclinedAt,
            DeclineReasons = reasons,
        };
    }
}
