using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Models;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Queries;
using Nullref.HireHub.Services.Core.Features.Interview.Models;

namespace Nullref.HireHub.MobileApi.Controllers.Candidate;

/// <summary>Interview slot picking in the app, in place of the emailed scheduling page. The same pick as the token link (one shared core in Services.Core), but authorised by
/// the candidate's session: the offer must belong to one of the candidate's own applications, otherwise it is a 404. A closed or expired offer is a coded 409
/// (<c>slot_offer_closed</c>, <c>slot_offer_expired</c>).</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = CandidateAuthDefaults.Scheme)]
[HasPermissionSkipValidate]
public class CandidateInterviewsController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidate/interviews/slot-offers";

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [SwaggerOperation(Summary = "An interview slot offer of one of my applications, open or closed")]
    public async Task<ActionResult<CandidateSlotOfferModel>> GetSlotOffer([FromRoute, Required] Guid id)
        => Ok(await mediator.Send(new GetSlotOfferCandidateInterviewQuery(id)));

    [HttpPost($"{{{nameof(id)}:guid}}/select")]
    [SwaggerOperation(Summary = "Picks one of the offered interview times; books the interview and tells the recruiter")]
    public async Task<ActionResult<PublicInterviewConfirmationModel>> ExecuteSelectSlot([FromRoute, Required] Guid id, [FromBody, Required] SelectInterviewSlotModel model)
        => Ok(await mediator.Send(new SelectSlotCandidateInterviewCommand(id, model)));
}
