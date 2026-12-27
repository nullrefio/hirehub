using System.Security.Claims;
using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Services;
using Nullref.HireHub.Services.Core.Features.MobileSession.Commands;
using Nullref.HireHub.Services.Core.Features.MobileSession.Models;
using Nullref.HireHub.Services.Core.Features.MobileSession.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Candidate;

/// <summary>The candidate's signed-in devices. CandidateBearer only: the candidate context middleware has already answered 401 to anything else (a staff token
/// included) and filled the candidate context the service reads, so a candidate only ever sees and removes their own devices.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = CandidateAuthDefaults.Scheme)]
[HasPermissionSkipValidate]
public class CandidateSessionsController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidate/sessions";

    [HttpGet]
    [SwaggerOperation(Summary = "Lists the candidate's signed-in devices; the calling device is marked as current")]
    public async Task<ActionResult<ListItemsModel<MobileSessionModel>>> GetList()
    {
        Guid? currentSessionId = Guid.TryParse(User.FindFirstValue(MobileClaimTypes.SessionId), out var id) ? id : null;
        return Ok(await mediator.Send(new ListMobileSessionQuery(currentSessionId)));
    }

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [SwaggerOperation(Summary = "Signs one of the candidate's devices out: revokes its refresh chain and switches its push registration off")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        await mediator.Send(new RevokeMobileSessionCommand(id));
        return NoContent();
    }
}
