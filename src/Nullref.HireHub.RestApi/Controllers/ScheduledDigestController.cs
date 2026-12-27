using MediatR;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Commands;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Models;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The signed-in user's weekly digests (Chunk 63d, AGENCY-WORKFLOW-PLAN.md): "every Monday at 8, send me my numbers". Like <c>desk/me</c> they need a signed-in staff user and no permission: a digest is always the caller's own, built with the
/// caller's own permissions, and nobody else's is ever listed, changed or sent (a 404). What a section may hold is decided in the service: the spread needs View Rates and View Analytics and goes by e-mail only; a chat digest needs the permission
/// to see the chat channels. The background loop sends them (<c>AutomationPollingBackgroundService</c>); there is no endpoint for that.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class ScheduledDigestController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "digests";
    internal const string OptionsPath = "options";
    internal const string SendNowPath = "send-now";

    [HttpGet]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets the signed-in user's weekly digests")]
    public async Task<ActionResult<ListItemsModel<ScheduledDigestModel>>> GetList()
        => Ok(await mediator.Send(new ListMineScheduledDigestQuery()));

    [HttpGet(OptionsPath)]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets what the digest settings may offer the signed-in user: chat channels, spread, queues and the limit")]
    public async Task<ActionResult<DigestOptionsModel>> GetOptions()
        => Ok(await mediator.Send(new GetOptionsScheduledDigestQuery()));

    [HttpPost]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Adds a weekly digest for the signed-in user")]
    public async Task<ActionResult<ScheduledDigestModel>> Create([FromBody, Required] SaveScheduledDigestModel model)
        => Ok(await mediator.Send(new CreateScheduledDigestCommand(model)));

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Changes one of the signed-in user's weekly digests")]
    public async Task<ActionResult<ScheduledDigestModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] SaveScheduledDigestModel model)
        => Ok(await mediator.Send(new UpdateScheduledDigestCommand(id, model)));

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Removes one of the signed-in user's weekly digests")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        await mediator.Send(new DeleteScheduledDigestCommand(id));
        return NoContent();
    }

    /// <summary>Sends the digest now, as it would go out at its slot, without using up the week's slot. A digest that could not go out is a 200 whose result says why.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{SendNowPath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Sends one of the signed-in user's weekly digests now")]
    public async Task<ActionResult<DigestSendResultModel>> ExecuteSendNow([FromRoute, Required] Guid id)
        => Ok(await mediator.Send(new SendNowScheduledDigestCommand(id)));
}
