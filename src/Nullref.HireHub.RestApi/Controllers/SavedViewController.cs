using MediatR;
using Nullref.HireHub.Services.Core.Features.SavedView.Commands;
using Nullref.HireHub.Services.Core.Features.SavedView.Models;
using Nullref.HireHub.Services.Core.Features.SavedView.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// TIER0-CHUNK5-SPEC.md §9. Every action carries [HasPermissionSkipValidate] rather than
/// [HasPermission(...)] — not the same as carrying no attribute at all. The codebase convention
/// (HasPermissionAttribute.cs's own doc comment, and UserAccountController.Me's precedent) is
/// that every action opts in to a permission check or explicitly opts out; a SavedView isn't
/// gated by PermissionConstants at all, ownership inside SavedViewService is the whole check
/// (spec §0 Decision 7), so every action here opts out the same way Me() does.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class SavedViewController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "saved-views";
    internal const string GridStatePath = "grid-state";
    internal const string QueuePinPath = "queue-pin";

    [HttpGet]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets the caller's saved views for a subject")]
    public async Task<ActionResult<ListItemsModel<SavedViewModel>>> GetList([FromQuery, Required] SavedViewSubjectConstants subject)
    {
        var query = new ListSavedViewQuery(subject);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets a saved view by id")]
    public async Task<ActionResult<SavedViewModel>> Get([FromRoute, Required] Guid id)
    {
        var query = new GetSavedViewQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Creates a saved view")]
    public async Task<ActionResult<SavedViewModel>> Create([FromBody, Required] CreateSavedViewModel model)
    {
        var command = new CreateSavedViewCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Updates a saved view by id")]
    public async Task<ActionResult<SavedViewModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] UpdateSavedViewModel model)
    {
        var command = new UpdateSavedViewCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Stores the pipeline grid's columns and sort on a view the caller owns (Chunk 59a). Ownership is the check, as for Update; someone else's view is a 404.</summary>
    [HttpPut($"{{{nameof(id)}:guid}}/{GridStatePath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Stores the pipeline grid's columns and sort on a saved view")]
    public async Task<ActionResult<SavedViewModel>> UpdateGridState([FromRoute, Required] Guid id, [FromBody, Required] SaveSavedViewGridStateModel model)
    {
        var command = new SaveGridStateSavedViewCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Pins the view into the Queues page's rail as a custom queue, or unpins it (Chunk 60b). Ownership is the check; someone else's view is a 404.</summary>
    [HttpPut($"{{{nameof(id)}:guid}}/{QueuePinPath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Pins a saved view into the Queues page as a custom queue, or unpins it")]
    public async Task<ActionResult<SavedViewModel>> UpdateQueuePin([FromRoute, Required] Guid id, [FromBody, Required] SaveSavedViewQueuePinModel model)
    {
        var command = new SaveQueuePinSavedViewCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Deletes a saved view by id")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        var command = new DeleteSavedViewCommand(id);
        await mediator.Send(command);
        return NoContent();
    }
}
