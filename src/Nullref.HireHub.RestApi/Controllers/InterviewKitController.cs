using MediatR;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Scorecard.Commands;
using Nullref.HireHub.Services.Core.Features.Scorecard.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// InterviewKit CRUD (TIER0-CHUNK11-SPEC.md §0 Decision 3, §7) — ManageJobs-gated for write.
/// The read action is ViewCandidates job-scoped, the same shape TicketController.GetHistory
/// already uses — but [HasJobPermission] can't be used directly here: its route-param
/// resolution needs a Job or a Ticket id (JobAuthorizationService.JobResourceKind has no
/// "Panel" case), and this controller's route only carries an InterviewPanel id. The read
/// action therefore resolves panelId -> ticketId manually via
/// IInterviewKitService.GetTicketIdForPanel, then calls
/// IJobAuthorizationService.HasResourcePermission itself, the same check
/// CheckJobPermissionFilter runs internally, rather than forcing the mismatch through the
/// attribute (stated plainly here, not a silent workaround).
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class InterviewKitController(
    IMediator mediator,
    IJobAuthorizationService jobAuthorizationService,
    IUserContextService userContextService)
    : ApiControllerBase
{
    internal const string ControllerMainPath = "interview-panels/{panelId:guid}/kit";

    [HttpGet]
    [SwaggerOperation(Summary = "Gets the interview kit for an interview panel")]
    public async Task<ActionResult<InterviewKitModel>> Get([FromRoute, Required] Guid panelId)
    {
        if (!await CanReadPanel(panelId))
            return Forbid();

        var query = new GetInterviewKitQuery(panelId);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Creates the interview kit for an interview panel")]
    public async Task<ActionResult<InterviewKitModel>> Create([FromRoute, Required] Guid panelId, [FromBody, Required] SaveInterviewKitModel model)
    {
        var command = new CreateInterviewKitCommand(panelId, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut]
    [HasPermission(PermissionConstants.ManageJobs)]
    [SwaggerOperation(Summary = "Updates the interview kit for an interview panel")]
    public async Task<ActionResult<InterviewKitModel>> Update([FromRoute, Required] Guid panelId, [FromBody, Required] SaveInterviewKitModel model)
    {
        var command = new UpdateInterviewKitCommand(panelId, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    private async Task<bool> CanReadPanel(Guid panelId)
    {
        var ticketIdQuery = new GetTicketIdForPanelInterviewKitQuery(panelId);
        var ticketId = await mediator.Send(ticketIdQuery);
        if (ticketId == null)
            return false;

        return await jobAuthorizationService.HasResourcePermission(
            userContextService.UserId, ticketId.Value, JobResourceKind.Ticket, PermissionConstants.ViewCandidates);
    }
}
