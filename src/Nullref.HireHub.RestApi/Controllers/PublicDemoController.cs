using MediatR;
using Nullref.HireHub.Services.Core.Features.Auth.Models;
using Nullref.HireHub.Services.Core.Features.DemoSite.Models;
using Nullref.HireHub.Services.Core.Features.DemoSite.Queries;
using Nullref.HireHub.Services.Core.Features.DemoSite.Services;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// DEMO SITE ONLY: pick-and-click staff sign-in (NEW-FEATURES-PLAN.md Chunk 47). Anonymous, and 404
/// unless <c>DemoSite:StaffLoginsEnabled</c> is true (default false), so production exposes nothing.
/// The route shares the "/api/v1/public" prefix with the per-tenant public controllers, so
/// PublicTenantResolutionMiddleware skips the reserved "demo" segment (see it).
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{PublicPath}/{ControllerMainPath}")]
[AllowAnonymous]
[HasPermissionSkipValidate]
[EnableRateLimiting("demo-staff-login")]
public class PublicDemoController(IMediator mediator) : ApiControllerBase
{
    internal const string PublicPath = "public";
    internal const string ControllerMainPath = "demo";
    internal const string StatusPath = "status";
    internal const string StaffAccountsPath = "staff-accounts";
    internal const string StaffLoginPath = "staff-login";

    [HttpGet($"{StatusPath}")]
    [EnableRateLimiting("candidate-auth-demo-links")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [SwaggerOperation(Summary = "DEMO ONLY: cheap check (no database access) that demo sign-in is on; 204 when DemoSite:StaffLoginsEnabled is true, otherwise 404")]
    public async Task<IActionResult> GetStatus()
    {
        return (await mediator.Send(new IsEnabledDemoSignInQuery())).Enabled ? NoContent() : NotFound();
    }

    [HttpGet($"{StaffAccountsPath}")]
    [EnableRateLimiting("candidate-auth-demo-links")]
    [ProducesResponseType(typeof(List<DemoStaffAccountModel>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [SwaggerOperation(Summary = "DEMO ONLY: the demo personas a visitor can sign in as (never their e-mail); 404 unless DemoSite:StaffLoginsEnabled is true")]
    public async Task<ActionResult<List<DemoStaffAccountModel>>> GetStaffAccounts()
    {
        try
        {
            return Ok(await mediator.Send(new ListStaffAccountsDemoSignInQuery()));
        }
        catch (DemoSignInDisabledException)
        {
            return NotFound();
        }
    }

    [HttpPost($"{StaffLoginPath}")]
    [ProducesResponseType(typeof(LoginResponseModel), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [SwaggerOperation(Summary = "DEMO ONLY: signs in as a demo persona without a password; 404 unless DemoSite:StaffLoginsEnabled is true or the key is unknown")]
    public async Task<ActionResult<LoginResponseModel>> ExecuteStaffLogin([FromBody, Required] DemoStaffLoginRequestModel request)
    {
        try
        {
            return Ok(await mediator.Send(new SignInDemoSignInQuery(request)));
        }
        catch (DemoSignInDisabledException)
        {
            return NotFound();
        }
    }
}
