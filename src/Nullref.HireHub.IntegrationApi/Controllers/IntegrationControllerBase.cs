using System.Net.Mime;
using Microsoft.AspNetCore.RateLimiting;
using Nullref.HireHub.IntegrationApi.Limits;

namespace Nullref.HireHub.IntegrationApi.Controllers;

/// <summary>
/// Base of every IntegrationApi controller: JSON only, API version 1, and the ApiToken scheme named
/// explicitly at class level (the architecture tests require exactly this on every controller, with no
/// [AllowAnonymous] and no staff permission attributes). ApiToken is also the host's default scheme; the
/// explicit name keeps the rule readable and survives a future second scheme.
/// Every controller is under the per-client "integration" rate limit (spec section 7, Chunk 46f: a token bucket of 600 requests a
/// minute, burst 100, partitioned by integration client); the resume upload replaces it with "integration-upload". The limiter
/// runs after the client middleware, so unauthenticated and blocked requests never consume a client's allowance.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Consumes(MediaTypeNames.Application.Json)]
[Produces(MediaTypeNames.Application.Json)]
[Authorize(AuthenticationSchemes = "ApiToken")]
[EnableRateLimiting(IntegrationRateLimitExtensions.PolicyName)]
public abstract class IntegrationControllerBase : ControllerBase
{
}
