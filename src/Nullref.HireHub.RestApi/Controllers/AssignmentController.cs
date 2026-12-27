using MediatR;
using Nullref.HireHub.Services.Core.Features.Assignment.Commands;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Queries;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The assignment timeline (Chunk 54b, PLACEMENT-INSIGHTS-PLAN.md): one row per clinician with a bar per assignment and the markers on it. Reading needs ViewCandidates, the same gate as the candidate's assignments
/// list, and the caller's job visibility is applied inside the service (a confidential job is never drawn for someone who cannot see it). It never returns rates or margin; those stay on the ticket's assignment record
/// behind ViewRates. (Changing an assignment, extend included, goes through <c>tickets/{id}/assignment</c>.)
///
/// Chunk 64b adds <c>GET assignments/clear-to-start</c> (scheduled starts whose required credentials are not all ready, with the GP at stake).
///
/// Chunk 54c adds the ending-soon redeployment queue: <c>GET assignments/ending-soon</c>, <c>POST assignments/{id}/redeploy</c> and <c>POST assignments/{id}/redeploy-outcome</c>. Unlike the ticket routes, these take the
/// <b>assignment</b> id (the queue row's <c>assignmentId</c>); the service finds the ticket and applies the caller's job visibility.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class AssignmentController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "assignments";
    internal const string TimelinePath = "timeline";
    internal const string EndingSoonPath = "ending-soon";
    internal const string ClearToStartPath = "clear-to-start";
    internal const string RedeployPath = "redeploy";
    internal const string RedeployOutcomePath = "redeploy-outcome";

    // Chunk 57b: `facility ?? string.Empty` - the generated query constructor throws ArgumentNullException for a null string parameter even when it is declared `string?` (the same happens for
    // DeskService.GetMine's timeZone and AnalyticsService.GetDemand's groupBy), so a request without ?facility= was a 500. The service treats a blank facility as "no filter".
    /// <summary>The window is at most 18 months (422 <c>window_too_large</c> / <c>invalid_window</c>); with neither end given it runs from one month before today for nine months. At most 200 rows and 1000 bars come back, then <c>truncated</c> is true.</summary>
    [HttpGet(TimelinePath)]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets the assignment timeline (a row per clinician, a bar per assignment, markers for expiring credentials)")]
    public async Task<ActionResult<AssignmentTimelineModel>> GetTimeline([FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null, [FromQuery] Guid? recruiterUserId = null, [FromQuery] string? facility = null, [FromQuery] Guid? clientId = null)
        => Ok(await mediator.Send(new GetAssignmentTimelineQuery(from, to, recruiterUserId, facility ?? string.Empty, clientId)));

    /// <summary>Active assignments (never ended early or cancelled) whose last day is today or at most <c>days</c> days away, soonest first, each with the top three open jobs that fit the clinician and why, and the newest
    /// outcome logged. <c>days</c> is 1 to 90 (422 <c>invalid_days</c>), 28 by default; at most 200 rows, then <c>truncated</c>. ViewCandidates; the caller's job visibility is applied inside the service.
    /// No rate, margin or demographic field is ever part of the answer.</summary>
    [HttpGet(EndingSoonPath)]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets the ending-soon redeployment queue (assignments ending within the look-ahead, with the best matching open jobs and why)")]
    public async Task<ActionResult<EndingSoonModel>> GetEndingSoon([FromQuery] int days = 28, [FromQuery] Guid? clientId = null)
        => Ok(await mediator.Send(new ListEndingSoonAssignmentRedeploymentQuery(days, clientId)));

    /// <summary>Scheduled assignments (not ended early or cancelled) that start after today and within <c>days</c> days (1 to 60, 14 by default; 422 <c>invalid_days</c>) whose job requires credentials that are not all ready for the whole
    /// assignment (judged to its last day), soonest start first, at most 200 rows then <c>truncated</c>. ViewCandidates; the caller's job visibility is applied inside the service. The GP at stake is filled only with ViewRates (otherwise
    /// <c>ratesHidden</c> is true and every money field null).</summary>
    [HttpGet(ClearToStartPath)]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets the scheduled assignments starting within N days whose required credentials are not all ready, with the GP at stake")]
    public async Task<ActionResult<ClearToStartModel>> GetClearToStart([FromQuery] int days = ClearToStartRules.DefaultDays)
        => Ok(await mediator.Send(new ListClearToStartQuery(days)));

    /// <summary>Gives the assignment's clinician a ticket for an open job (source "Redeployment"). EditCandidates, tenant-wide, like creating a ticket. Idempotent: an existing ticket for the clinician and job is returned
    /// with <c>created</c> false. 404 for an assignment or job the caller cannot see; 422 <c>same_job</c>, <c>assignment_cancelled</c>, <c>job_closed</c>.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{RedeployPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Adds the clinician of an ending assignment to an open job's pipeline")]
    public async Task<ActionResult<RedeployResultModel>> ExecuteRedeploy([FromRoute, Required] Guid id, [FromBody, Required] RedeployModel model)
        => Ok(await mediator.Send(new RedeployAssignmentRedeploymentCommand(id, model)));

    /// <summary>Logs what came of asking the clinician what is next (Not interested, Extending, Placed elsewhere) with an optional note. EditCandidates. The assignment itself is not changed; extending goes through
    /// <c>tickets/{id}/assignment/extend</c>.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{RedeployOutcomePath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Logs the outcome of a redeployment conversation for an ending assignment")]
    public async Task<ActionResult<RedeployOutcomeModel>> ExecuteRecordRedeployOutcome([FromRoute, Required] Guid id, [FromBody, Required] RecordRedeployOutcomeModel model)
        => Ok(await mediator.Send(new RecordOutcomeAssignmentRedeploymentCommand(id, model)));
}
