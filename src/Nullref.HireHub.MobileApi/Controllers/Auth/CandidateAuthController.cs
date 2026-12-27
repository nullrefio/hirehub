using MediatR;
using Microsoft.AspNetCore.RateLimiting;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Commands;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Models;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Queries;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Services;

namespace Nullref.HireHub.MobileApi.Controllers.Auth;

/// <summary>
/// The candidate side of mobile sign-in (MOBILE-APP-PLAN.md section 3.3): pick the agency, get the link and code by email, then verify by link token or by code.
/// Every action is anonymous (the emailed secret IS the credential) and shares the <see cref="CandidatePolicy"/> rate limit. Refresh and logout are the shared
/// <c>auth/refresh</c> and <c>auth/logout</c> of the <see cref="AuthController"/>. Failures answer bare 400s with no hint about which check failed.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[HasPermissionSkipValidate]
[AllowAnonymous]
[EnableRateLimiting(CandidatePolicy)]
public class CandidateAuthController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "auth/candidate";
    internal const string AgenciesPath = "agencies";
    internal const string RequestLinkPath = "request-link";
    internal const string VerifyPath = "verify";
    internal const string VerifyCodePath = "verify-code";
    internal const string DemoAccountsPath = "demo-accounts";
    internal const string DemoLoginPath = "demo-login";

    /// <summary>Per client address, 10 a minute (the website's "candidate-auth" limit); the per-email throttle (3 per 15 minutes) is the sender's.</summary>
    public const string CandidatePolicy = "candidate-auth";

    [HttpGet(AgenciesPath)]
    [SwaggerOperation(Summary = "Searches the agencies a candidate can sign in to by name (at least 2 characters; name, slug, logo) (anonymous)")]
    public async Task<ActionResult<ListItemsModel<AgencyModel>>> GetAgencies([FromQuery] string? q)
        => Ok(await mediator.Send(new SearchAgenciesCandidateMobileAuthQuery(q ?? string.Empty)));

    // Always 202 with an empty body, whether or not the agency or the email matched: the service validates the shape and queues the work.
    [HttpPost(RequestLinkPath)]
    [SwaggerOperation(Summary = "Requests the sign-in email (link and 6-digit code) for a candidate of an agency; always answers 202 (anonymous)")]
    public async Task<IActionResult> QueueRequestLink([FromBody, Required] CandidateMobileRequestLinkModel model)
    {
        await mediator.Send(new RequestLinkCandidateMobileAuthCommand(model));
        return Accepted();
    }

    [HttpPost(VerifyPath)]
    [SwaggerOperation(Summary = "Exchanges the token of the emailed link for a candidate access token and a rotating refresh token (anonymous)")]
    public async Task<ActionResult<CandidateLoginResponseModel>> ExecuteVerify([FromBody, Required] CandidateMobileVerifyModel model)
    {
        try
        {
            return Ok(await mediator.Send(new VerifyCandidateMobileAuthCommand(model)));
        }
        catch (CandidateLinkInvalidException)
        {
            return BadRequest();
        }
    }

    [HttpPost(VerifyCodePath)]
    [SwaggerOperation(Summary = "Exchanges the emailed 6-digit code for a candidate access token and a rotating refresh token; 5 wrong attempts burn the code (anonymous)")]
    public async Task<ActionResult<CandidateLoginResponseModel>> ExecuteVerifyCode([FromBody, Required] CandidateMobileVerifyCodeModel model)
    {
        try
        {
            return Ok(await mediator.Send(new VerifyCodeCandidateMobileAuthCommand(model)));
        }
        catch (CandidateLinkInvalidException)
        {
            return BadRequest();
        }
    }

    // DEMO ONLY (DemoSite:CandidateLinksEnabled, default false): a bare 404 when the switch is off, the agency is unknown or the key is not a candidate of it.
    [HttpGet(DemoAccountsPath)]
    [SwaggerOperation(Summary = "DEMO ONLY: sample candidates of an agency to pick from, without emails; 404 unless DemoSite:CandidateLinksEnabled is true (anonymous)")]
    public async Task<ActionResult<ListItemsModel<DemoCandidateAccountModel>>> GetDemoAccounts([FromQuery] string? tenantSlug)
    {
        try
        {
            return Ok(await mediator.Send(new GetDemoAccountsCandidateMobileAuthQuery(tenantSlug ?? string.Empty)));
        }
        catch (DemoAccountsUnavailableException)
        {
            return NotFound();
        }
    }

    [HttpPost(DemoLoginPath)]
    [SwaggerOperation(Summary = "DEMO ONLY: signs a sample candidate in with no email and no code (same response as verify-code); 404 unless DemoSite:CandidateLinksEnabled is true (anonymous)")]
    public async Task<ActionResult<CandidateLoginResponseModel>> ExecuteDemoLogin([FromBody, Required] CandidateMobileDemoLoginModel model)
    {
        try
        {
            return Ok(await mediator.Send(new DemoLoginCandidateMobileAuthCommand(model)));
        }
        catch (DemoAccountsUnavailableException)
        {
            return NotFound();
        }
    }
}
