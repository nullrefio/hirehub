using MediatR;
using Nullref.HireHub.Services.Core.Features.Assignment.Commands;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>The reasons for calling a placement off (Chunk 67a): readable by anyone who works the board or edits candidates (the end and cancel dialogs pick from it; the same OR-gate as the outcome reasons), changed by ManageOutcomeReasons.
/// Reasons are never deleted, only retired, so past fall-offs keep their label: there is no delete route.</summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class AssignmentCancellationReasonController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "assignment-cancellation-reasons";

    [HttpGet]
    [HasPermission(PermissionConstants.ManageOutcomeReasons, PermissionConstants.ViewKanbanBoard, PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Gets the reasons for calling a placement off in list order, optionally with the retired ones")]
    public async Task<ActionResult<ListItemsModel<AssignmentCancellationReasonModel>>> GetList([FromQuery] bool includeInactive = false)
        => Ok(await mediator.Send(new ListAssignmentCancellationReasonQuery(includeInactive)));

    [HttpPost]
    [HasPermission(PermissionConstants.ManageOutcomeReasons)]
    [SwaggerOperation(Summary = "Creates a reason for calling a placement off")]
    public async Task<ActionResult<AssignmentCancellationReasonModel>> Create([FromBody, Required] SaveAssignmentCancellationReasonModel model)
        => Ok(await mediator.Send(new CreateAssignmentCancellationReasonCommand(model)));

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageOutcomeReasons)]
    [SwaggerOperation(Summary = "Updates a reason for calling a placement off by id (switch IsActive off to retire it)")]
    public async Task<ActionResult<AssignmentCancellationReasonModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] SaveAssignmentCancellationReasonModel model)
        => Ok(await mediator.Send(new UpdateAssignmentCancellationReasonCommand(id, model)));
}
