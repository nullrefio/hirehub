using MediatR;
using Nullref.HireHub.Services.Core.Features.Chat.Commands;
using Nullref.HireHub.Services.Core.Features.Chat.Models;
using Nullref.HireHub.Services.Core.Features.Chat.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>Slack / Microsoft Teams notification channels (Chunk 50b). Managing them is a company-settings action; the read
/// actions also serve the automation editor's channel picker. The webhook address is a secret: it is accepted on create/update
/// and never returned, only its last six characters.</summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class ChatChannelController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "chat-channels";

    [HttpGet]
    [HasPermission(PermissionConstants.ManageCompanySettings, PermissionConstants.ManageAutomations)]
    [SwaggerOperation(Summary = "Gets the Slack / Teams channels (webhook addresses are never returned)")]
    public async Task<ActionResult<ListItemsModel<ChatChannelModel>>> GetList()
    {
        var result = await mediator.Send(new ListChatChannelQuery());
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageCompanySettings, PermissionConstants.ManageAutomations)]
    [SwaggerOperation(Summary = "Gets a Slack / Teams channel by id")]
    public async Task<ActionResult<ChatChannelModel>> Get([FromRoute, Required] Guid id)
    {
        var result = await mediator.Send(new GetChatChannelQuery(id));
        return Ok(result);
    }

    [HttpPost]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Creates a Slack / Teams channel; the webhook address must be on the provider's allowed hosts")]
    public async Task<ActionResult<ChatChannelModel>> Create([FromBody, Required] SaveChatChannelModel model)
    {
        var result = await mediator.Send(new CreateChatChannelCommand(model));
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Updates a Slack / Teams channel; a blank webhook address keeps the saved one")]
    public async Task<ActionResult<ChatChannelModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] SaveChatChannelModel model)
    {
        var result = await mediator.Send(new UpdateChatChannelCommand(id, model));
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Deletes a Slack / Teams channel")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        await mediator.Send(new DeleteChatChannelCommand(id));
        return NoContent();
    }

    [HttpPost($"{{{nameof(id)}:guid}}/test")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Sends one test message to the channel now and reports whether it was accepted")]
    public async Task<ActionResult<ChatChannelTestResultModel>> ExecuteTest([FromRoute, Required] Guid id)
    {
        var result = await mediator.Send(new TestChatChannelCommand(id));
        return Ok(result);
    }
}
