using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Models;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Queries;
using Nullref.HireHub.Services.Core.Features.Offer.Models;

namespace Nullref.HireHub.MobileApi.Controllers.Candidate;

/// <summary>The offer screen: read an offer extended to me, accept it with a typed-name e-signature or decline it with an optional reason. The same core as the emailed offer
/// page, authorised by the candidate's session: an offer that is not on one of my own applications (or was never extended to me) is a 404, an offer already answered or
/// rescinded a coded 409 (<c>offer_not_open</c>).</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = CandidateAuthDefaults.Scheme)]
[HasPermissionSkipValidate]
public class CandidateOffersController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidate/offers";

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [SwaggerOperation(Summary = "An offer extended to me: the letter, the terms and (while open) the reasons I can give for declining")]
    public async Task<ActionResult<CandidateOfferModel>> GetOffer([FromRoute, Required] Guid id)
        => Ok(await mediator.Send(new GetCandidateOfferQuery(id)));

    [HttpPost($"{{{nameof(id)}:guid}}/accept")]
    [SwaggerOperation(Summary = "Accepts the offer with a typed-name e-signature (signedByName); the signing time is the server's")]
    public async Task<ActionResult<CandidateOfferModel>> ExecuteAcceptOffer([FromRoute, Required] Guid id, [FromBody, Required] AcceptOfferModel model)
        => Ok(await mediator.Send(new AcceptCandidateOfferCommand(id, model)));

    [HttpPost($"{{{nameof(id)}:guid}}/decline")]
    [SwaggerOperation(Summary = "Declines the offer, optionally with one of the offer's decline reasons")]
    public async Task<ActionResult<CandidateOfferModel>> ExecuteDeclineOffer([FromRoute, Required] Guid id, [FromBody] DeclineOfferModel? model)
        => Ok(await mediator.Send(new DeclineCandidateOfferCommand(id, model ?? new DeclineOfferModel())));
}
