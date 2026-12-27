using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.Device.Commands;
using Nullref.HireHub.Services.Core.Features.Device.Models;

namespace Nullref.HireHub.MobileApi.Controllers.Devices;

/// <summary>The calling device's push registration (MOBILE-APP-PLAN.md section 7.1). Any signed-in recruiter or candidate may register their own device, so there is no permission to check.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = $"{JwtBearerDefaults.AuthenticationScheme},{CandidateAuthDefaults.Scheme}")]
[HasPermissionSkipValidate]
[RequireSignedInParty]
public class DevicesController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "devices";
    internal const string CurrentPath = "current";

    [HttpPut(CurrentPath)]
    [SwaggerOperation(Summary = "Registers or updates the calling device (push token, app version, locale, time zone)")]
    public async Task<ActionResult<DeviceModel>> UpsertCurrent([FromBody, Required] UpsertDeviceModel model)
        => Ok(await mediator.Send(new UpsertCurrentDeviceCommand(model)));
}
