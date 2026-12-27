using MediatR;
using Nullref.HireHub.Services.Core.Features.Wallboard.Commands;
using Nullref.HireHub.Services.Core.Features.Wallboard.Models;
using Nullref.HireHub.Services.Core.Features.Wallboard.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The TV wallboard (Chunk 63e, AGENCY-WORKFLOW-PLAN.md): this week's counts for the whole agency, the recruiter leaderboard, this week's starts, today's submittals and the work queue counts, for a screen on a wall. Like
/// <c>desk/me</c> it needs a signed-in staff user and no permission: it carries counts and staff names only. Candidate names are left out unless the company turns <c>WallboardShowsNames</c> on (and then only for a caller who may read
/// candidates); a rate, the spread or a demographic field is never returned. Confidential jobs the caller may not see are not counted.
///
/// <c>kiosk-token</c> (Manage Company Settings) manages the company's kiosk link, the revocable credential a TV uses to show the wallboard with no login through <see cref="PublicWallboardController"/>: GET says whether one exists, POST makes or
/// replaces it and returns the plaintext token once, DELETE revokes it. The token and its hash are never returned again.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class WallboardController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "wallboard";
    internal const string KioskTokenPath = "kiosk-token";

    /// <summary><c>timeZone</c> is the screen's IANA zone (for example <c>America/Chicago</c>); it only decides where the Monday-to-Sunday week and "today" start. Unknown or missing means UTC.</summary>
    [HttpGet]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Gets the TV wallboard: this week's counts, the recruiter leaderboard, starts, today's submittals and the queue counts")]
    public async Task<ActionResult<WallboardModel>> Get([FromQuery] string? timeZone = null)
        => Ok(await mediator.Send(new GetWallboardQuery(timeZone ?? string.Empty)));

    [HttpGet(KioskTokenPath)]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Gets whether the company has a wallboard kiosk link, and when it was made; never the token")]
    public async Task<ActionResult<WallboardKioskStatusModel>> GetKioskToken()
        => Ok(await mediator.Send(new GetStatusWallboardKioskQuery()));

    [HttpPost(KioskTokenPath)]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Makes (or replaces) the wallboard kiosk token; the plaintext token is returned once and never again")]
    public async Task<ActionResult<WallboardKioskTokenModel>> CreateKioskToken()
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await mediator.Send(new CreateWallboardKioskCommand()));
    }

    [HttpDelete(KioskTokenPath)]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Revokes the wallboard kiosk link")]
    public async Task<IActionResult> DeleteKioskToken()
    {
        await mediator.Send(new DeleteWallboardKioskCommand());
        return NoContent();
    }
}
