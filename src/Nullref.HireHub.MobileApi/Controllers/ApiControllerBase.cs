using System.Net.Mime;

namespace Nullref.HireHub.MobileApi.Controllers;

/// <summary>
/// Base of every MobileApi controller: JSON only, API version 1. Authentication is NOT opted into here: the host's
/// fallback authorization policy requires an authenticated user on every endpoint, and anonymous access is an explicit
/// <c>[AllowAnonymous]</c> on the action or controller (MOBILE-APP-PLAN.md section 2.2). Routes live under
/// <c>api/v1/candidate</c> (candidate context middleware) and <c>api/v1/recruiter</c> (staff), plus the shared
/// <c>api/v1/meta</c>, <c>auth</c>, <c>devices</c> and <c>notifications</c> areas.
/// </summary>
[ApiController]
[ApiVersion("1")]
[Consumes(MediaTypeNames.Application.Json)]
[Produces(MediaTypeNames.Application.Json)]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>Route prefix reserved for the candidate context middleware (CandidateBearer, "/api/v1/candidate").</summary>
    public const string CandidateRoutePrefix = "api/v1/candidate";

    /// <summary>Route prefix reserved for staff (recruiter) endpoints.</summary>
    public const string RecruiterRoutePrefix = "api/v1/recruiter";
}
