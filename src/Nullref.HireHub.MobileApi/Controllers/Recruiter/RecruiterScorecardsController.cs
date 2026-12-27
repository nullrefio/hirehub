using Nullref.HireHub.DataStorage.Domain.Types;
using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Commands;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Queries;
using Nullref.HireHub.Services.Core.Features.Scorecard.Models;

namespace Nullref.HireHub.MobileApi.Controllers.Recruiter;

/// <summary>The scorecard form of an interview I sat on, its autosaved draft and its submission. Gated by <c>SubmitScorecard</c> like the web's "mine" routes;
/// the service also requires the caller to be on the interview panel. Keyed by the interview panel id (see <see cref="RecruiterScorecardFormModel"/>).</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[RequireStaffContext]
public class RecruiterScorecardsController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "recruiter/scorecards";
    internal const string SubmitPath = "submit";

    [HttpGet($"{{{nameof(interviewPanelId)}:guid}}")]
    [HasPermission(PermissionConstants.SubmitScorecard)]
    [SwaggerOperation(Summary = "The scorecard form of an interview (attributes by category, questions) with my draft or submission")]
    public async Task<ActionResult<RecruiterScorecardFormModel>> Get([FromRoute, Required] Guid interviewPanelId)
        => Ok(await mediator.Send(new GetRecruiterScorecardQuery(interviewPanelId)));

    [HttpPut($"{{{nameof(interviewPanelId)}:guid}}")]
    [HasPermission(PermissionConstants.SubmitScorecard)]
    [SwaggerOperation(Summary = "Saves my draft (autosave): ratings, answers, overall recommendation and notes; the whole draft is replaced")]
    public async Task<ActionResult<ScorecardSubmissionModel>> Update([FromRoute, Required] Guid interviewPanelId, [FromBody, Required] SaveScorecardSubmissionModel model)
        => Ok(await mediator.Send(new SaveRecruiterScorecardCommand(interviewPanelId, model)));

    [HttpPost($"{{{nameof(interviewPanelId)}:guid}}/{SubmitPath}")]
    [HasPermission(PermissionConstants.SubmitScorecard)]
    [SwaggerOperation(Summary = "Submits my saved draft (an overall recommendation is required); it can no longer be changed")]
    public async Task<ActionResult<ScorecardSubmissionModel>> ExecuteSubmit([FromRoute, Required] Guid interviewPanelId)
        => Ok(await mediator.Send(new SubmitRecruiterScorecardCommand(interviewPanelId)));
}
