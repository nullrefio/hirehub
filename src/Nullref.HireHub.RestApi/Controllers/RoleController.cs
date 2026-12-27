using MediatR;
using Nullref.HireHub.Services.Core.Features.Role.Commands;
using Nullref.HireHub.Services.Core.Features.Role.Models;
using Nullref.HireHub.Services.Core.Features.Role.Queries;
using Nullref.HireHub.Services.Core.Features.Role.Services;

namespace Nullref.HireHub.RestApi.Controllers;

[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class RoleController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "roles";

    [HttpGet]
    [HasPermission(PermissionConstants.ManageRoles)]
    [SwaggerOperation(Summary = "Gets the list of roles for the tenant")]
    public async Task<ActionResult<ListItemsModel<RoleModel>>> GetList()
    {
        var query = new ListRoleQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost]
    [HasPermission(PermissionConstants.ManageRoles)]
    [SwaggerOperation(Summary = "Creates a role")]
    public async Task<ActionResult<RoleModel>> Create([FromBody, Required] CreateRoleModel model)
    {
        var command = new CreateRoleCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageRoles)]
    [SwaggerOperation(Summary = "Updates a role by id")]
    public async Task<ActionResult<RoleModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] UpdateRoleModel model)
    {
        try
        {
            var command = new UpdateRoleCommand(id, model);
            var result = await mediator.Send(command);
            return Ok(result);
        }
        catch (RoleNotEditableException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageRoles)]
    [SwaggerOperation(Summary = "Deletes a role by id")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        try
        {
            var command = new DeleteRoleCommand(id);
            await mediator.Send(command);
            return NoContent();
        }
        catch (RoleNotEditableException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
