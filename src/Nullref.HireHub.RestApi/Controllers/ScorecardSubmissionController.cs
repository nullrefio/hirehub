using MediatR;
using Nullref.HireHub.Services.Core.Features.Scorecard.Commands;
using Nullref.HireHub.Services.Core.Features.Scorecard.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// A participant's own scorecard submission over an InterviewKit (TIER0-CHUNK11-SPEC.md §0
/// Decisions 6/8, §7). The "mine" write actions are SubmitScorecard-gated. List needs at least
/// one of SubmitScorecard OR ViewScorecards to reach the endpoint at all — expressed directly as
/// [HasPermission(SubmitScorecard, ViewScorecards)], since HasPermissionAttribute's own filter
/// (CheckPermissionFilter) already ORs every permission passed to its params array
/// (`_permissions.Any(effectivePermissions.Contains)`, confirmed by reading its source before
/// writing this controller) — no manual/stacked check was needed here. The service's own
/// Decision 6 gate (IScorecardSubmissionService.List) then decides what the caller actually
/// sees: a caller who only holds SubmitScorecard (not ViewScorecards) still reaches this action,
/// but the service narrows the result to their own row unless their own submission is
/// Submitted.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{InterviewKitsPath}/{{kitId:guid}}/{ControllerMainPath}")]
[Authorize]
public class ScorecardSubmissionController(IMediator mediator) : ApiControllerBase
{
    internal const string InterviewKitsPath = "interview-kits";
    internal const string ControllerMainPath = "submissions";
    internal const string MinePath = "mine";
    internal const string SubmitPath = "submit";

    [HttpGet]
    [HasPermission(PermissionConstants.SubmitScorecard, PermissionConstants.ViewScorecards)]
    [SwaggerOperation(Summary = "Gets the scorecard submissions for an interview kit by kit id")]
    public async Task<ActionResult<ListItemsModel<ScorecardSubmissionModel>>> GetList([FromRoute, Required] Guid kitId)
    {
        var query = new ListScorecardSubmissionQuery(kitId);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{MinePath}")]
    [HasPermission(PermissionConstants.SubmitScorecard)]
    [SwaggerOperation(Summary = "Gets the caller's own scorecard submission for an interview kit by kit id")]
    public async Task<ActionResult<ScorecardSubmissionModel>> GetMine([FromRoute, Required] Guid kitId)
    {
        var query = new GetMineScorecardSubmissionQuery(kitId);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPut($"{MinePath}")]
    [HasPermission(PermissionConstants.SubmitScorecard)]
    [SwaggerOperation(Summary = "Creates or updates the caller's own scorecard submission for an interview kit by kit id")]
    public async Task<ActionResult<ScorecardSubmissionModel>> UpsertMine([FromRoute, Required] Guid kitId, [FromBody, Required] SaveScorecardSubmissionModel model)
    {
        var command = new CreateOrUpdateMineScorecardSubmissionCommand(kitId, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{MinePath}/{SubmitPath}")]
    [HasPermission(PermissionConstants.SubmitScorecard)]
    [SwaggerOperation(Summary = "Submits the caller's own scorecard submission for an interview kit by kit id")]
    public async Task<ActionResult<ScorecardSubmissionModel>> ExecuteSubmitMine([FromRoute, Required] Guid kitId)
    {
        var command = new SubmitMineScorecardSubmissionCommand(kitId);
        var result = await mediator.Send(command);
        return Ok(result);
    }
}
