using MediatR;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Commands;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Models;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// Admin management of the tenant's integration clients (Chunk 46b, INTEGRATION-API-SPEC.md section 4): the outside
/// systems that push data through the IntegrationApi host, each with its own tokens. Staff endpoint on the default
/// JWT scheme, gated by ManageCompanySettings like the API tokens it groups. The slug is chosen on create and can
/// never change; there is no delete (deactivate is the kill switch, and it can be undone with activate).
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class IntegrationClientController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "integration-clients";
    internal const string DeactivatePath = "deactivate";
    internal const string ActivatePath = "activate";

    [HttpGet]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Gets the tenant's integration clients with their tokens and last-seen time")]
    public async Task<ActionResult<ListItemsModel<IntegrationClientModel>>> GetList()
    {
        var query = new ListIntegrationClientQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Creates an integration client; the slug must be unique and can never be changed afterwards")]
    public async Task<ActionResult<IntegrationClientModel>> Create([FromBody, Required] CreateIntegrationClientModel model)
    {
        var command = new CreateIntegrationClientCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Updates an integration client's name, source label, defaults and description (not its slug)")]
    public async Task<ActionResult<IntegrationClientModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] UpdateIntegrationClientModel model)
    {
        var command = new UpdateIntegrationClientCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{DeactivatePath}")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Deactivates an integration client: every request of its tokens gets 403 integration_client_inactive (idempotent)")]
    public async Task<ActionResult<IntegrationClientModel>> ExecuteDeactivate([FromRoute, Required] Guid id)
    {
        var command = new DeactivateIntegrationClientCommand(id);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{ActivatePath}")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Reactivates an integration client (idempotent)")]
    public async Task<ActionResult<IntegrationClientModel>> ExecuteActivate([FromRoute, Required] Guid id)
    {
        var command = new ActivateIntegrationClientCommand(id);
        var result = await mediator.Send(command);
        return Ok(result);
    }
}
