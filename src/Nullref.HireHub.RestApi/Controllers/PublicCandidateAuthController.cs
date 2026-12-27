using MediatR;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The anonymous candidate magic-link sign-in API (CANDIDATE-HUB-PLAN.md §2.2). [AllowAnonymous]
/// because the caller has no credential yet — the emailed token IS the credential;
/// [HasPermissionSkipValidate] to satisfy the repo-wide "every action opts in or explicitly out"
/// validation (CONVENTIONS.md §9). Uses its own "candidate-auth" rate-limit policy, partitioned
/// per client IP and much tighter than "public-application": these two endpoints can trigger
/// outbound email and are the only way to obtain a candidate session.
///
/// The "{tenantSlug}" route segment is consumed by PublicTenantResolutionMiddleware before any
/// action here runs (an unknown slug is a 404 there), same as every other public controller.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{PublicPath}/{{tenantSlug}}/{ControllerMainPath}")]
[AllowAnonymous]
[HasPermissionSkipValidate]
[EnableRateLimiting("candidate-auth")]
public class PublicCandidateAuthController(IMediator mediator) : ApiControllerBase
{
    internal const string PublicPath = "public";
    internal const string ControllerMainPath = "candidate-auth";
    internal const string RequestLinkPath = "request-link";
    internal const string VerifyPath = "verify";
    internal const string DemoLinksPath = "demo-links";

    // Always 202 with the same (empty) body, whether or not the email matched a candidate: the
    // service only validates the address shape and queues the work for a background worker.
    [HttpPost($"{RequestLinkPath}")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [SwaggerOperation(Summary = "Requests a sign-in link be emailed to a candidate; always answers 202")]
    public async Task<IActionResult> QueueRequestLink([FromBody, Required] RequestCandidateLinkModel model)
    {
        await mediator.Send(new RequestLinkCandidateAuthCommand(model));
        return Accepted();
    }

    // Every failure (unknown, expired, used, wrong tenant, malformed) is the same bare 400.
    [HttpPost($"{VerifyPath}")]
    [SwaggerOperation(Summary = "Exchanges an emailed sign-in token for a candidate session token")]
    public async Task<ActionResult<CandidateSessionModel>> ExecuteVerify([FromBody, Required] VerifyCandidateLinkModel model)
    {
        try
        {
            return Ok(await mediator.Send(new VerifyCandidateAuthCommand(model)));
        }
        catch (CandidateLinkInvalidException)
        {
            return BadRequest();
        }
    }

    // DEMO SITE ONLY: mints real single-use sign-in tokens for a few sample candidates so the demo
    // login page can render clickable "magic links". 404 unless DemoSite:CandidateLinksEnabled is
    // true (default false), so production exposes nothing. Uses its own looser per-IP policy
    // because the login page calls it on every load (for two demo tenants).
    [HttpGet($"{DemoLinksPath}")]
    [EnableRateLimiting("candidate-auth-demo-links")]
    [ProducesResponseType(typeof(List<DemoCandidateLinkModel>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [SwaggerOperation(Summary = "DEMO ONLY: sample-candidate sign-in links with real tokens; 404 unless DemoSite:CandidateLinksEnabled is true")]
    public async Task<ActionResult<List<DemoCandidateLinkModel>>> GetDemoLinks()
    {
        try
        {
            return Ok(await mediator.Send(new GetDemoLinksCandidateAuthCommand()));
        }
        catch (DemoCandidateLinksDisabledException)
        {
            return NotFound();
        }
    }
}
