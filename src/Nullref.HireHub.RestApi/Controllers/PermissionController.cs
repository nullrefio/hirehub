using MediatR;
using Nullref.HireHub.Services.Core.Features.Permission.Models;
using Nullref.HireHub.Services.Core.Features.Permission.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class PermissionController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "permissions";

    [HttpGet]
    [HasPermission(PermissionConstants.ManageRoles)]
    [SwaggerOperation(Summary = "Gets a list of all permissions")]
    public async Task<ActionResult<ListItemsModel<PermissionModel>>> GetList()
    {
        var query = new ListPermissionQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }
}
