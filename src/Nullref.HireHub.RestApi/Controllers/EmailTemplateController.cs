using MediatR;
using Nullref.HireHub.Services.Core.Features.Email.Commands;
using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>EmailTemplate CRUD (TIER0-CHUNK9-SPEC.md §8) — the other half of the
/// ManageOutcomeReasons-gated tenant-configuration surface, alongside OutcomeReasonController.</summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class EmailTemplateController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "email-templates";

    [HttpGet]
    // Read access is shared with everyone who works the board (rejecting, emailing); writes stay admin-only.
    [HasPermission(PermissionConstants.ManageOutcomeReasons, PermissionConstants.ViewKanbanBoard, PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Gets the list of email templates")]
    public async Task<ActionResult<ListItemsModel<EmailTemplateModel>>> GetList()
    {
        var query = new ListEmailTemplateQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageOutcomeReasons, PermissionConstants.ViewKanbanBoard, PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Gets an email template by id")]
    public async Task<ActionResult<EmailTemplateModel>> Get([FromRoute, Required] Guid id)
    {
        var query = new GetEmailTemplateQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost]
    [HasPermission(PermissionConstants.ManageOutcomeReasons)]
    [SwaggerOperation(Summary = "Creates an email template")]
    public async Task<ActionResult<EmailTemplateModel>> Create([FromBody, Required] SaveEmailTemplateModel model)
    {
        var command = new CreateEmailTemplateCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageOutcomeReasons)]
    [SwaggerOperation(Summary = "Updates an email template by id")]
    public async Task<ActionResult<EmailTemplateModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] SaveEmailTemplateModel model)
    {
        var command = new UpdateEmailTemplateCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageOutcomeReasons)]
    [SwaggerOperation(Summary = "Deletes an email template by id")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        var command = new DeleteEmailTemplateCommand(id);
        await mediator.Send(command);
        return NoContent();
    }
}
