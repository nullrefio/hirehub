using MediatR;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// A candidate's licence map (Chunk 53c, PLACEMENT-INSIGHTS-PLAN.md): "which states can she work in?". Built from the Verified licences in the candidate's credential wallet (a compact/NLC licence
/// counts for every member state of the compact; an expired licence is reported as Expired and never counted by the "licensed in" filters). Needs ViewCandidates, the same as the profile it appears on.
/// It returns states only, never a document, a licence number or a file. (The "licensed in" candidate-list filter is the <c>licensedIn</c> query parameter of <c>GET candidates</c>.)
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}/{{candidateId:guid}}/{LicenceStatesPath}")]
[Authorize]
public class CandidateLicenceStateController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "candidates";
    internal const string LicenceStatesPath = "licence-states";

    [HttpGet]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets the US states a candidate may work in, from their Verified licences (single-state and compact), with expired ones marked")]
    public async Task<ActionResult<CandidateLicenceStatesModel>> Get([FromRoute, Required] Guid candidateId)
        => Ok(await mediator.Send(new GetForCandidateLicenceStateQuery(candidateId)));
}
