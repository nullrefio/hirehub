using MediatR;
using Nullref.HireHub.Services.Core.Features.Desk.Models;
using Nullref.HireHub.Services.Core.Features.Desk.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// My Desk (Chunk 55a, PLACEMENT-INSIGHTS-PLAN.md): the home page's one aggregate, the web twin of the mobile app's <c>recruiter/today</c>. Like <c>users/me</c> it needs a signed-in staff user and no permission:
/// every number and line is built from the caller's own jobs, tickets, interviews and conversations, and the service decides what a user with a narrow role sees (a hiring manager gets no stalled or unread lines, and
/// the credentials tile and ending-soon lines appear only for a caller who holds ViewCandidates). Job visibility, confidential jobs included, is applied inside the service.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class DeskController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "desk";
    internal const string MePath = "me";

    /// <summary><c>timeZone</c> is the browser's IANA zone (for example <c>America/Chicago</c>); it only decides where the Monday-to-Sunday weeks start. Unknown or missing means UTC.</summary>
    [HttpGet(MePath)]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets the signed-in user's desk: this week's numbers with 12-week series, expiring credentials and the to-do list")]
    public async Task<ActionResult<DeskModel>> GetMe([FromQuery] string? timeZone = null)
        => Ok(await mediator.Send(new GetMineDeskQuery(timeZone ?? string.Empty)));
}
