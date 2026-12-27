using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Commands;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Models;
using Nullref.HireHub.Services.Core.Features.MobileAuth.Services;
using Nullref.HireHub.Services.Core.Features.MobileSession.Commands;

namespace Nullref.HireHub.MobileApi.Controllers.Auth;

/// <summary>
/// Mobile sign-in (MOBILE-APP-PLAN.md sections 3.2 and 3.4). <c>staff/login</c> and <c>refresh</c> are the only anonymous actions of the host's
/// auth area: both run before the caller has a usable access token, and both have their own rate-limit policy (<see cref="StaffLoginPolicy"/>,
/// <see cref="RefreshPolicy"/>). <c>logout</c> needs the access token, so it knows the session it ends; both sides use it (a staff or a candidate token), and
/// refresh serves both too (the session's kind decides). The candidate sign-in actions live in the <see cref="CandidateAuthController"/>.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[HasPermissionSkipValidate]
public class AuthController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "auth";
    internal const string StaffLoginPath = "staff/login";
    internal const string RefreshPath = "refresh";
    internal const string LogoutPath = "logout";

    /// <summary>Per client address, 10 a minute, on top of the per-email lockout the service applies.</summary>
    public const string StaffLoginPolicy = "staff-login";

    /// <summary>Per client address, 30 a minute.</summary>
    public const string RefreshPolicy = "mobile-refresh";

    [HttpPost(StaffLoginPath)]
    [AllowAnonymous]
    [EnableRateLimiting(StaffLoginPolicy)]
    [SwaggerOperation(Summary = "Signs a recruiter in with e-mail and password; returns a 60 minute access token, a rotating refresh token and the profile (anonymous)")]
    public async Task<ActionResult<StaffLoginResponseModel>> ExecuteStaffLogin([FromBody, Required] StaffLoginRequestModel request)
    {
        try
        {
            return Ok(await mediator.Send(new StaffLoginMobileAuthCommand(request)));
        }
        catch (InvalidCredentialsException)
        {
            return Unauthorized();
        }
        catch (StaffLoginLockedException)
        {
            Response.Headers.RetryAfter = (15 * 60).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return StatusCode(StatusCodes.Status429TooManyRequests);
        }
    }

    [HttpPost(RefreshPath)]
    [AllowAnonymous]
    [EnableRateLimiting(RefreshPolicy)]
    [SwaggerOperation(Summary = "Exchanges a refresh token for a new access token and a new refresh token (the old one dies; presenting it again revokes the device's chain) (anonymous)")]
    public async Task<ActionResult<MobileTokensModel>> ExecuteRefresh([FromBody, Required] RefreshRequestModel request)
    {
        try
        {
            return Ok(await mediator.Send(new RefreshMobileAuthCommand(request)));
        }
        catch (InvalidRefreshTokenException)
        {
            return Unauthorized();
        }
    }

    [HttpPost(LogoutPath)]
    [Authorize(AuthenticationSchemes = $"{JwtBearerDefaults.AuthenticationScheme},{CandidateAuthDefaults.Scheme}")]
    [RequireSignedInParty]
    [SwaggerOperation(Summary = "Signs the calling device out (recruiter or candidate): revokes its session and switches its push registration off")]
    public async Task<IActionResult> DeleteSession()
    {
        // A token without a session claim (a web token) has no mobile session to end.
        if (Guid.TryParse(User.FindFirstValue(MobileClaimTypes.SessionId), out var sessionId))
            await mediator.Send(new LogoutMobileSessionCommand(sessionId));

        return NoContent();
    }
}
