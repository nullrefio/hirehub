using MediatR;
using Nullref.HireHub.Services.Core.Features.StaffAction.Commands;
using Nullref.HireHub.Services.Core.Features.StaffAction.Models;
using Nullref.HireHub.Services.Core.Features.StaffAction.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The anonymous one-click staff action API (Chunk 51): approve or reject an offer, or advance a candidate, from a link in an
/// email. [AllowAnonymous] because the emailed token IS the credential; [HasPermissionSkipValidate] to satisfy the repo-wide
/// "every action opts in or explicitly out" validation. The permission the person needs is checked by the service on every call
/// (their own, at the moment of use), not by a filter. Uses its own "staff-action" rate-limit policy: 20 requests a minute per
/// client address.
///
/// The token travels in the POST body, never in a URL: a URL is logged and cached, a body is not. Both endpoints are POST on
/// purpose even though resolve only reads, and both answer Cache-Control: no-store because a valid resolve carries
/// compensation. The web page reads the token from the URL fragment and calls execute only when a button is pressed, so an
/// email scanner that opens the link cannot use it up.
///
/// The "{tenantSlug}" route segment is consumed by PublicTenantResolutionMiddleware before any action here runs (an unknown
/// slug is a 404 there). A token of another tenant resolves to the same "invalid" answer as a made-up one.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{PublicPath}/{{tenantSlug}}/{ControllerMainPath}")]
[AllowAnonymous]
[HasPermissionSkipValidate]
[EnableRateLimiting("staff-action")]
public class PublicStaffActionController(IMediator mediator) : ApiControllerBase
{
    internal const string PublicPath = "public";
    internal const string ControllerMainPath = "staff-actions";
    internal const string ResolvePath = "resolve";
    internal const string ExecutePath = "execute";

    [HttpPost($"{ResolvePath}")]
    [SwaggerOperation(Summary = "Tells what an emailed staff action link is for and whether it can be used now; changes nothing")]
    public async Task<ActionResult<StaffActionSummaryModel>> ExecuteResolve([FromBody, Required] ResolveStaffActionModel model)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await mediator.Send(new ResolveStaffActionTokenQuery(model)));
    }

    [HttpPost($"{ExecutePath}")]
    [SwaggerOperation(Summary = "Uses an emailed staff action link once: approves or rejects the offer, or advances the candidate")]
    public async Task<ActionResult<StaffActionResultModel>> Execute([FromBody, Required] ExecuteStaffActionModel model)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await mediator.Send(new ExecuteStaffActionTokenCommand(model)));
    }
}
