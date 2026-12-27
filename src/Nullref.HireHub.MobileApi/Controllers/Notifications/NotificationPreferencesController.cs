using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.Notification.Commands;
using Nullref.HireHub.Services.Core.Features.Notification.Models;
using Nullref.HireHub.Services.Core.Features.Notification.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Notifications;

/// <summary>The caller's push / email / quiet-hours choice per notification type (MOBILE-APP-PLAN.md sections 7.1 and 7.5). The list is the types of the caller's own
/// side (recruiter or candidate), with the defaults filled in for types never changed.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = $"{JwtBearerDefaults.AuthenticationScheme},{CandidateAuthDefaults.Scheme}")]
[HasPermissionSkipValidate]
[RequireSignedInParty]
public class NotificationPreferencesController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "notification-preferences";

    [HttpGet]
    [SwaggerOperation(Summary = "The caller's notification preferences, one entry per type of their side")]
    public async Task<ActionResult<ListItemsModel<NotificationPreferenceModel>>> Get()
        => Ok(await mediator.Send(new GetPreferencesNotificationQuery()));

    [HttpPut]
    [SwaggerOperation(Summary = "Changes the preferences of the given types (types left out keep their choice) and returns the full list")]
    public async Task<ActionResult<ListItemsModel<NotificationPreferenceModel>>> Update([FromBody, Required] UpdateNotificationPreferencesModel model)
        => Ok(await mediator.Send(new UpdatePreferencesNotificationCommand(model)));
}
