using MediatR;
using Nullref.HireHub.Services.Core.Features.Wallboard.Models;
using Nullref.HireHub.Services.Core.Features.Wallboard.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The wallboard for a TV with no login (Chunk 63e follow-up): the same <see cref="WallboardModel"/> as <see cref="WallboardController"/>, built by the same service, for a screen that presents the company's kiosk token. [AllowAnonymous] because the
/// token IS the credential; [HasPermissionSkipValidate] to satisfy the repo-wide "every action opts in or explicitly out" validation. The token travels in the <c>X-Kiosk-Token</c> header, never in the URL (a URL is logged and cached): the web page reads it
/// from the URL fragment, which the browser never sends to a server, and puts it in this header. A missing, wrong or revoked token is a 404, the same as an unknown tenant. Read only, never cached, and not audited per request. Uses the public career-site
/// rate-limit policy (60 requests a minute per client address); a screen polls once a minute.
///
/// What the screen may see: the counts the staff wallboard shows for every ticket except those of confidential jobs, staff names, job titles, the five work queues that are not about the clinician, and candidate names only when the company's
/// <c>WallboardShowsNames</c> switch is on. Never a rate, the spread or a demographic field. The "{tenantSlug}" route segment is consumed by PublicTenantResolutionMiddleware before this action runs.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{PublicPath}/{{tenantSlug}}/{ControllerMainPath}")]
[AllowAnonymous]
[HasPermissionSkipValidate]
[EnableRateLimiting("public-career-site")]
public class PublicWallboardController(IMediator mediator) : ApiControllerBase
{
    internal const string PublicPath = "public";
    internal const string ControllerMainPath = "wallboard";
    internal const string KioskTokenHeader = "X-Kiosk-Token";

    /// <summary><c>timeZone</c> is the screen's IANA zone, as for the staff wallboard; unknown or missing means UTC.</summary>
    [HttpGet]
    [SwaggerOperation(Summary = "Gets the TV wallboard for a screen that presents the company's kiosk token in the X-Kiosk-Token header")]
    public async Task<ActionResult<WallboardModel>> GetKioskWallboard([FromHeader(Name = KioskTokenHeader)] string? kioskToken = null, [FromQuery] string? timeZone = null)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await mediator.Send(new GetPublicWallboardKioskQuery(kioskToken ?? string.Empty, timeZone ?? string.Empty)));
    }
}
