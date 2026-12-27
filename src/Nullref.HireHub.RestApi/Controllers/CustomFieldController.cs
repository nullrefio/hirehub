using MediatR;
using Nullref.HireHub.Services.Core.Features.CustomField.Commands;
using Nullref.HireHub.Services.Core.Features.CustomField.Models;
using Nullref.HireHub.Services.Core.Features.CustomField.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class CustomFieldController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "custom-fields";

    [HttpGet]
    // Read access is shared with everyone who works the board: the ticket detail needs the field definitions.
    [HasPermission(PermissionConstants.ManageCustomFields, PermissionConstants.ViewKanbanBoard, PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Gets the list of custom fields")]
    public async Task<ActionResult<ListItemsModel<CustomFieldModel>>> GetList()
    {
        var query = new ListCustomFieldQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost]
    [HasPermission(PermissionConstants.ManageCustomFields)]
    [SwaggerOperation(Summary = "Creates a custom field")]
    public async Task<ActionResult<CustomFieldModel>> Create([FromBody, Required] CreateCustomFieldModel model)
    {
        var command = new CreateCustomFieldCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageCustomFields)]
    [SwaggerOperation(Summary = "Updates a custom field by id")]
    public async Task<ActionResult<CustomFieldModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] UpdateCustomFieldModel model)
    {
        var command = new UpdateCustomFieldCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageCustomFields)]
    [SwaggerOperation(Summary = "Deletes a custom field by id")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        var command = new DeleteCustomFieldCommand(id);
        await mediator.Send(command);
        return NoContent();
    }
}
