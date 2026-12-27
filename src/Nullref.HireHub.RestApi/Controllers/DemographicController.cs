using MediatR;
using Nullref.HireHub.Services.Core.Features.Demographic.Commands;
using Nullref.HireHub.Services.Core.Features.Demographic.Models;
using Nullref.HireHub.Services.Core.Features.Demographic.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// TIER0-CHUNK3-SPEC.md §8. Submit/Decline are gated behind EditCandidates as an EXPLICIT
/// PLACEHOLDER, not a real product decision - there is no candidate-facing authentication
/// anywhere in this codebase yet (Chunk 7, FEATURES.md §4.2), so today only an internal
/// recruiter/coordinator can call these on a candidate's behalf, which is not the voluntary
/// self-service flow FEATURES.md §8.4 describes. See RestApi/AGENTS.md.
///
/// Every write and the aggregate read are audited from DemographicDataService itself, not via
/// [HasAudited] here - see that service's own doc comment for why.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class DemographicController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "demographics";
    internal const string SubmitPath = "submit";
    internal const string DeclinePath = "decline";
    internal const string AggregatesPath = "aggregates";

    [HttpPost($"{{{nameof(candidateId)}:guid}}/{SubmitPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Submits a candidate's demographic responses")]
    public async Task<IActionResult> UpdateNoReturnSubmit([FromRoute, Required] Guid candidateId, [FromBody, Required] SubmitDemographicModel model)
    {
        var command = new SubmitDemographicDataCommand(candidateId, model);
        await mediator.Send(command);
        return NoContent();
    }

    [HttpPost($"{{{nameof(candidateId)}:guid}}/{DeclinePath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Records a candidate's decline to submit demographic data")]
    public async Task<IActionResult> UpdateNoReturnDecline([FromRoute, Required] Guid candidateId)
    {
        var command = new DeclineDemographicDataCommand(candidateId);
        await mediator.Send(command);
        return NoContent();
    }

    [HttpGet($"{AggregatesPath}")]
    [HasPermission(PermissionConstants.ViewDemographicAggregates)]
    [SwaggerOperation(Summary = "Gets aggregate demographic data grouped by a key")]
    public async Task<ActionResult<DemographicAggregateModel>> GetAggregates([FromQuery, Required] string groupByKey)
    {
        var query = new GetAggregatesDemographicDataQuery(groupByKey);
        var result = await mediator.Send(query);
        return Ok(result);
    }
}
