using MediatR;
using Nullref.HireHub.Services.Core.Features.StaffPassword.Commands;
using Nullref.HireHub.Services.Core.Features.StaffPassword.Models;
using Nullref.HireHub.Services.Core.Features.StaffPassword.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The anonymous set-password API (M20): the page behind the emailed "choose your password" link that a user created by an integration
/// receives, and "I forgot my password" for every staff user. [AllowAnonymous] because the emailed single-use token IS the credential;
/// [HasPermissionSkipValidate] to satisfy the repo-wide "every action opts in or explicitly out" validation. Same "staff-action" rate limit
/// (20 a minute per client address) and the same transport rules as <see cref="PublicStaffActionController"/>: the token travels in the
/// POST body, never in a URL; the web page reads it from the URL fragment and calls <c>set</c> only when the person submits the form, so an
/// email scanner that opens the link cannot spend it; every answer is Cache-Control: no-store. <c>request-reset</c> is silent (204 for a known, an
/// unknown, an inactive or a throttled address).
///
/// The "{tenantSlug}" route segment is consumed by PublicTenantResolutionMiddleware before any action here runs (an unknown slug is a 404 there).
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{PublicPath}/{{tenantSlug}}/{ControllerMainPath}")]
[AllowAnonymous]
[HasPermissionSkipValidate]
[EnableRateLimiting("staff-action")]
public class PublicStaffPasswordController(IMediator mediator) : ApiControllerBase
{
    internal const string PublicPath = "public";
    internal const string ControllerMainPath = "staff-password";
    internal const string ResolvePath = "resolve";
    internal const string SetPath = "set";
    internal const string RequestResetPath = "request-reset";

    [HttpPost($"{ResolvePath}")]
    [SwaggerOperation(Summary = "Tells whether an emailed set-password link can be used now; changes nothing")]
    public async Task<ActionResult<StaffPasswordLinkModel>> ExecuteResolve([FromBody, Required] ResolveStaffPasswordModel model)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await mediator.Send(new ResolveStaffPasswordQuery(model)));
    }

    [HttpPost($"{SetPath}")]
    [SwaggerOperation(Summary = "Uses an emailed set-password link once to choose the password (it must satisfy the password policy); other mobile sessions of the person end")]
    public async Task<ActionResult<StaffPasswordResultModel>> ExecuteSetPassword([FromBody, Required] SetStaffPasswordModel model)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await mediator.Send(new SetPasswordStaffPasswordCommand(model)));
    }

    [HttpPost($"{RequestResetPath}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [SwaggerOperation(Summary = "Emails a staff user a link to choose a new password; always 204, whether or not the address is known")]
    public async Task<IActionResult> UpdateNoReturnRequestReset([FromBody, Required] RequestStaffPasswordResetModel model)
    {
        Response.Headers.CacheControl = "no-store";
        await mediator.Send(new RequestResetStaffPasswordCommand(model));
        return NoContent();
    }
}
