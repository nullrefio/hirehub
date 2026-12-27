using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.Notification.Commands;
using Nullref.HireHub.Services.Core.Features.Notification.Models;
using Nullref.HireHub.Services.Core.Features.Notification.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Notifications;

/// <summary>The caller's notification inbox (MOBILE-APP-PLAN.md section 7.5, "any signed-in party"). Either side's token works; the service resolves the
/// caller's party from the candidate context or the staff user, so everyone only ever sees their own rows and there is no permission to check.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = $"{JwtBearerDefaults.AuthenticationScheme},{CandidateAuthDefaults.Scheme}")]
[HasPermissionSkipValidate]
[RequireSignedInParty]
public class NotificationsController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "notifications";
    internal const string ReadAllPath = "read-all";

    [HttpGet]
    [SwaggerOperation(Summary = "The caller's notifications, newest first, 25 per page, with the unread total")]
    public async Task<ActionResult<NotificationInboxModel>> GetInbox([FromQuery] int page = 1)
        => Ok(await mediator.Send(new GetInboxNotificationQuery(page)));

    [HttpPost($"{{{nameof(id)}:guid}}/read")]
    [SwaggerOperation(Summary = "Marks one of the caller's notifications read (idempotent)")]
    public async Task<IActionResult> UpdateNoReturnRead([FromRoute, Required] Guid id)
    {
        await mediator.Send(new MarkReadNotificationCommand(id));
        return NoContent();
    }

    [HttpPost(ReadAllPath)]
    [SwaggerOperation(Summary = "Marks every unread notification of the caller read")]
    public async Task<IActionResult> UpdateNoReturnAllRead()
    {
        await mediator.Send(new MarkAllReadNotificationCommand());
        return NoContent();
    }
}
