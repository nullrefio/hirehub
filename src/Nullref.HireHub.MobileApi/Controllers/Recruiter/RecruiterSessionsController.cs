using System.Security.Claims;
using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Services;
using Nullref.HireHub.Services.Core.Features.MobileSession.Commands;
using Nullref.HireHub.Services.Core.Features.MobileSession.Models;
using Nullref.HireHub.Services.Core.Features.MobileSession.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Recruiter;

/// <summary>The recruiter's signed-in devices. Every recruiter manages their own devices, so there is no permission to check; the service only ever sees the caller's own rows.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[HasPermissionSkipValidate]
[RequireStaffContext]
public class RecruiterSessionsController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "recruiter/sessions";

    [HttpGet]
    [SwaggerOperation(Summary = "Lists the recruiter's signed-in devices; the calling device is marked as current")]
    public async Task<ActionResult<ListItemsModel<MobileSessionModel>>> GetList()
    {
        Guid? currentSessionId = Guid.TryParse(User.FindFirstValue(MobileClaimTypes.SessionId), out var id) ? id : null;
        return Ok(await mediator.Send(new ListMobileSessionQuery(currentSessionId)));
    }

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [SwaggerOperation(Summary = "Signs one of the recruiter's devices out: revokes its refresh chain and switches its push registration off")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        await mediator.Send(new RevokeMobileSessionCommand(id));
        return NoContent();
    }
}
