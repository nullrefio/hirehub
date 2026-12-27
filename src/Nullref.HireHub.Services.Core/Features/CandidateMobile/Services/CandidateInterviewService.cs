using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Models;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.Interview.Models;
using Nullref.HireHub.Services.Core.Features.Interview.Services;
using Nullref.HireHub.Services.Core.Features.Interview.Utilities;

namespace Nullref.HireHub.Services.Core.Features.CandidateMobile.Services;

public interface ICandidateInterviewService
{
    /// <summary>One interview slot offer of the candidate's own applications, open or closed. Someone else's offer is a 404.</summary>
    [QueryMethod]
    Task<CandidateSlotOfferModel> GetSlotOffer(Guid offerId);

    /// <summary>Picks a slot: the token flow's <see cref="IInterviewSlotOfferService"/> core, authorised by the candidate's session instead of the token. A closed or
    /// expired offer is a coded 409, someone else's a 404. The job's owners are notified (<c>CandidateActed</c>) by that core.</summary>
    [CommandMethod]
    Task<PublicInterviewConfirmationModel> SelectSlot(Guid offerId, SelectInterviewSlotModel model);
}

/// <summary>The candidate app's interview slot picking (MOBILE-APP-PLAN.md section 6.2): the same offers and the same pick as the emailed scheduling link, but the candidate is
/// identified by their session (<see cref="CandidateOwnership"/>), not by holding the token. The business rules live once, in <see cref="InterviewSlotOfferService"/>.</summary>
[ScopedLifetime]
public class CandidateInterviewService(
    IServiceConfiguration serviceConfiguration,
    ICandidateContextService candidateContext,
    IInterviewSlotOfferService interviewSlotOfferService)
    : ServiceBase(serviceConfiguration), ICandidateInterviewService
{
    public async Task<CandidateSlotOfferModel> GetSlotOffer(Guid offerId)
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId);
        var offer = email == null
            ? null
            : await TenantContext.InterviewSlotOffer.AsNoTracking()
                .Include(x => x.Options)
                .Where(x => x.Id == offerId && x.Ticket!.Candidate!.Email != null && x.Ticket.Candidate.Email.ToLower() == email)
                .FirstOrDefaultAsync();
        offer.ThrowIfNotFound(nameof(GetSlotOffer));

        var jobTitle = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.Id == offer!.TicketId)
            .Select(x => x.Job!.Title)
            .FirstOrDefaultAsync();
        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();

        return new CandidateSlotOfferModel
        {
            Id = offer!.Id,
            TicketId = offer.TicketId,
            JobTitle = jobTitle ?? string.Empty,
            CompanyName = company?.Name ?? string.Empty,
            Status = offer.Status,
            IsExpired = offer.Status == InterviewSlotOfferStatusConstants.Open && offer.ExpiresAt <= DateTime.UtcNow,
            ExpiresAt = offer.ExpiresAt,
            Options = offer.Options.OrderBy(x => x.Start).Select(x => x.ToModel()).ToList(),
        };
    }

    public async Task<PublicInterviewConfirmationModel> SelectSlot(Guid offerId, SelectInterviewSlotModel model)
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId) ?? throw new ForbiddenException();
        return await interviewSlotOfferService.SelectSlotForCandidate(offerId, email, model);
    }
}
