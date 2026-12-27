using MediatR;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Commands;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// Weekly recruiter targets (Chunk 62b, AGENCY-WORKFLOW-PLAN.md): the admin page's data. Every action needs ManageUsers. A spread target is money: the service hides those rows from, and refuses writes by, a caller
/// without ViewRates. My Desk and the Team tab read the targets themselves (<c>desk/me</c>, <c>analytics/recruiter-conversion</c>), so no other endpoint is needed.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class RecruiterTargetController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "recruiter-targets";

    [HttpGet]
    [HasPermission(PermissionConstants.ManageUsers)]
    [SwaggerOperation(Summary = "Gets every weekly recruiter target (the team default and personal targets), with whether each is in force today")]
    public async Task<ActionResult<ListItemsModel<RecruiterTargetModel>>> GetList()
        => Ok(await mediator.Send(new ListRecruiterTargetQuery()));

    [HttpPost]
    [HasPermission(PermissionConstants.ManageUsers)]
    [SwaggerOperation(Summary = "Adds a weekly target for a recruiter or the team default, from a date")]
    public async Task<ActionResult<RecruiterTargetModel>> Create([FromBody, Required] SaveRecruiterTargetModel model)
        => Ok(await mediator.Send(new CreateRecruiterTargetCommand(model)));

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageUsers)]
    [SwaggerOperation(Summary = "Changes the amount and first day of a target row")]
    public async Task<ActionResult<RecruiterTargetModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] UpdateRecruiterTargetModel model)
        => Ok(await mediator.Send(new UpdateRecruiterTargetCommand(id, model)));

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageUsers)]
    [SwaggerOperation(Summary = "Removes a target row")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        await mediator.Send(new DeleteRecruiterTargetCommand(id));
        return NoContent();
    }
}
