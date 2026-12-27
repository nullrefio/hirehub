using MediatR;
using Nullref.HireHub.Services.Core.Features.Offer.Commands;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>OfferLetterTemplate CRUD (TIER0-CHUNK11B-SPEC.md §7) — ExtendOffer-gated per
/// Decision 11 (the person trusted to extend real offers is trusted to manage the templates used
/// when doing so), same shape Chunk 9's EmailTemplateController already established.</summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class OfferLetterTemplateController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "offer-letter-templates";

    [HttpGet]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Gets a list of all offer letter templates")]
    public async Task<ActionResult<ListItemsModel<OfferLetterTemplateModel>>> GetList()
    {
        var query = new ListOfferLetterTemplateQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Gets an offer letter template by id")]
    public async Task<ActionResult<OfferLetterTemplateModel>> Get([FromRoute, Required] Guid id)
    {
        var query = new GetOfferLetterTemplateQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Creates an offer letter template")]
    public async Task<ActionResult<OfferLetterTemplateModel>> Create([FromBody, Required] SaveOfferLetterTemplateModel model)
    {
        var command = new CreateOfferLetterTemplateCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Updates an offer letter template by id")]
    public async Task<ActionResult<OfferLetterTemplateModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] SaveOfferLetterTemplateModel model)
    {
        var command = new UpdateOfferLetterTemplateCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Deletes an offer letter template by id")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        var command = new DeleteOfferLetterTemplateCommand(id);
        await mediator.Send(command);
        return NoContent();
    }
}
