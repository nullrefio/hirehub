using MediatR;
using Nullref.HireHub.Services.Core.Features.Email.Commands;
using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>OutcomeReason CRUD (TIER0-CHUNK9-SPEC.md §8) — one half of the tenant-configuration
/// surface ManageOutcomeReasons gates, alongside EmailTemplateController.</summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class OutcomeReasonController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "outcome-reasons";

    [HttpGet]
    // Read access is shared with everyone who works the board (rejecting, emailing); writes stay admin-only.
    [HasPermission(PermissionConstants.ManageOutcomeReasons, PermissionConstants.ViewKanbanBoard, PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Gets a list of outcome reasons, optionally filtered by stage kind")]
    public async Task<ActionResult<ListItemsModel<OutcomeReasonModel>>> GetList([FromQuery] StageKindConstants? stageKind)
    {
        var query = new ListOutcomeReasonQuery(stageKind);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageOutcomeReasons, PermissionConstants.ViewKanbanBoard, PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Gets an outcome reason by id")]
    public async Task<ActionResult<OutcomeReasonModel>> Get([FromRoute, Required] Guid id)
    {
        var query = new GetOutcomeReasonQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost]
    [HasPermission(PermissionConstants.ManageOutcomeReasons)]
    [SwaggerOperation(Summary = "Creates an outcome reason")]
    public async Task<ActionResult<OutcomeReasonModel>> Create([FromBody, Required] SaveOutcomeReasonModel model)
    {
        var command = new CreateOutcomeReasonCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageOutcomeReasons)]
    [SwaggerOperation(Summary = "Updates an outcome reason by id")]
    public async Task<ActionResult<OutcomeReasonModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] SaveOutcomeReasonModel model)
    {
        var command = new UpdateOutcomeReasonCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageOutcomeReasons)]
    [SwaggerOperation(Summary = "Deletes an outcome reason by id")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        var command = new DeleteOutcomeReasonCommand(id);
        await mediator.Send(command);
        return NoContent();
    }
}
