using MediatR;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>Staff view of a candidate's availability and preferences (MOBILE-APP-PLAN.md section 6.4): read-only, with "Last confirmed". Only the candidate changes it, from the mobile app. Needs ViewCandidates.</summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}/{{candidateId:guid}}/{AvailabilityPath}")]
[Authorize]
public class CandidateAvailabilityController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidates";
    internal const string AvailabilityPath = "availability";

    [HttpGet]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets a candidate's availability and preferences (exists=false when they never filled it in)")]
    public async Task<ActionResult<CandidateAvailabilityModel>> Get([FromRoute, Required] Guid candidateId)
        => Ok(await mediator.Send(new GetStaffCandidateAvailabilityQuery(candidateId)));
}
