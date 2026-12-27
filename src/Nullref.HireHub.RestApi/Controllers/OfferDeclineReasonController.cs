using MediatR;
using Nullref.HireHub.Services.Core.Features.Offer.Commands;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>OfferDeclineReason CRUD (TIER0-CHUNK11B-SPEC.md §7) — ExtendOffer-gated, same
/// reasoning as OfferLetterTemplateController.</summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class OfferDeclineReasonController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "offer-decline-reasons";

    [HttpGet]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Gets a list of all offer decline reasons")]
    public async Task<ActionResult<ListItemsModel<OfferDeclineReasonModel>>> GetList()
    {
        var query = new ListOfferDeclineReasonQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Gets an offer decline reason by id")]
    public async Task<ActionResult<OfferDeclineReasonModel>> Get([FromRoute, Required] Guid id)
    {
        var query = new GetOfferDeclineReasonQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Creates an offer decline reason")]
    public async Task<ActionResult<OfferDeclineReasonModel>> Create([FromBody, Required] SaveOfferDeclineReasonModel model)
    {
        var command = new CreateOfferDeclineReasonCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Updates an offer decline reason by id")]
    public async Task<ActionResult<OfferDeclineReasonModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] SaveOfferDeclineReasonModel model)
    {
        var command = new UpdateOfferDeclineReasonCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Deletes an offer decline reason by id")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        var command = new DeleteOfferDeclineReasonCommand(id);
        await mediator.Send(command);
        return NoContent();
    }
}
