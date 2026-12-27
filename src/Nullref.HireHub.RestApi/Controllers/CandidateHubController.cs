using MediatR;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.RestApi.ServiceInstallers;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Models;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The read-only candidate hub API (CANDIDATE-HUB-PLAN.md §2.4/§2.5): the signed-in candidate's
/// profile and applications. Authenticated with the separate "CandidateBearer" scheme only, never
/// the staff default; CandidateContextMiddleware has already answered 401 for anything else and
/// filled ICandidateContextService, which is the only place the services read the caller from (no
/// email or id ever travels in the request). [HasPermissionSkipValidate] because the caller is
/// deliberately not a staff UserAccount and no staff permission applies (CONVENTIONS.md §9).
/// Named CandidateHubController because CandidateController is the staff candidate-records API
/// ("candidates"); this route is the singular "candidate". Reuses the per-IP "public-application"
/// rate-limit policy: a read-only, candidate-facing call of the same risk class as the portal.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize(AuthenticationSchemes = CandidateAuthDefaults.Scheme)]
[HasPermissionSkipValidate]
[EnableRateLimiting("public-application")]
public class CandidateHubController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidate";
    internal const string MePath = "me";
    internal const string ApplicationsPath = "applications";

    [HttpGet($"{MePath}")]
    [ProducesResponseType<CandidateHubMeModel>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [SwaggerOperation(Summary = "Gets the signed-in candidate's profile and company branding")]
    public async Task<ActionResult<CandidateHubMeModel>> GetMe()
    {
        var query = new GetMeCandidateHubQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{ApplicationsPath}")]
    [ProducesResponseType<ListItemsModel<CandidateApplicationModel>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [SwaggerOperation(Summary = "Gets the signed-in candidate's applications with their status and pending actions")]
    public async Task<ActionResult<ListItemsModel<CandidateApplicationModel>>> GetApplications()
    {
        var query = new GetApplicationsCandidateHubQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }
}
