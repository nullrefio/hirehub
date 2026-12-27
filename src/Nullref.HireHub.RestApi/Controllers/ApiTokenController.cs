using MediatR;
using Nullref.HireHub.Services.Core.Features.ApiToken.Commands;
using Nullref.HireHub.Services.Core.Features.ApiToken.Models;
using Nullref.HireHub.Services.Core.Features.ApiToken.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// Admin management of the tenant's machine-to-machine API tokens (Chunk 45). Staff endpoint on the
/// default JWT scheme, gated by ManageCompanySettings (no dedicated permission on purpose: a new
/// PermissionConstants member has no backfill path for existing tenants' roles). Create returns
/// the plaintext token exactly once; it is never retrievable afterwards.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class ApiTokenController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "api-tokens";

    [HttpGet]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Gets the list of API tokens for the tenant, newest first")]
    public async Task<ActionResult<ListItemsModel<ApiTokenModel>>> GetList()
    {
        var query = new ListApiTokenQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Creates an API token; the plaintext token is returned once and never again")]
    public async Task<ActionResult<CreatedApiTokenModel>> Create([FromBody, Required] CreateApiTokenModel model)
    {
        var command = new CreateApiTokenCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Deletes (revokes) an API token by id")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        var command = new DeleteApiTokenCommand(id);
        await mediator.Send(command);
        return NoContent();
    }
}
