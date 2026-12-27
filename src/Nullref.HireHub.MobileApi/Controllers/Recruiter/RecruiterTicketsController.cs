using Nullref.HireHub.DataStorage.Domain.Types;
using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Commands;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Queries;
using Nullref.HireHub.Services.Core.Features.Workflow.Models;

namespace Nullref.HireHub.MobileApi.Controllers.Recruiter;

/// <summary>Moving and rejecting candidates. The permission is the web's: MoveTicketStage, tenant-wide or through a grant on the ticket's job.
/// The workflow, rules and opening gate are the web's too (the service hands over to the same ticket service), so a refused move answers 409 or 422
/// with the reason.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[RequireStaffContext]
public class RecruiterTicketsController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "recruiter/tickets";
    internal const string MovePath = "move";
    internal const string RejectPath = "reject";
    internal const string TransitionsPath = "transitions";
    internal const string ReviewPath = "review";

    [HttpPost($"{{{nameof(ticketId)}:guid}}/{MovePath}")]
    [HasJobPermission(PermissionConstants.MoveTicketStage, JobResourceKind.Ticket, nameof(ticketId))]
    [SwaggerOperation(Summary = "Moves a candidate to another stage of the job's pipeline (swipe right, move to...)")]
    public async Task<ActionResult<RecruiterTicketCardModel>> ExecuteMove([FromRoute, Required] Guid ticketId, [FromBody, Required] MobileMoveTicketModel model)
        => Ok(await mediator.Send(new MoveRecruiterTicketCommand(ticketId, model)));

    [HttpPost($"{{{nameof(ticketId)}:guid}}/{RejectPath}")]
    [HasJobPermission(PermissionConstants.MoveTicketStage, JobResourceKind.Ticket, nameof(ticketId))]
    [SwaggerOperation(Summary = "Rejects a candidate with an outcome reason (swipe left): a move to the job's Rejected stage")]
    public async Task<ActionResult<RecruiterTicketCardModel>> ExecuteReject([FromRoute, Required] Guid ticketId, [FromBody, Required] MobileRejectTicketModel model)
        => Ok(await mediator.Send(new RejectRecruiterTicketCommand(ticketId, model)));

    [HttpGet($"{{{nameof(ticketId)}:guid}}/{TransitionsPath}")]
    [HasJobPermission(PermissionConstants.MoveTicketStage, JobResourceKind.Ticket, nameof(ticketId))]
    [SwaggerOperation(Summary = "The other stages of the ticket's pipeline with whether a move there is available now and, when not, why (the move-to sheet)")]
    public async Task<ActionResult<ListItemsModel<AvailableTransitionModel>>> GetTransitions([FromRoute, Required] Guid ticketId)
        => Ok(await mediator.Send(new GetTransitionsRecruiterTicketQuery(ticketId)));

    [HttpPost($"{{{nameof(ticketId)}:guid}}/{ReviewPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket, nameof(ticketId))]
    [SwaggerOperation(Summary = "The hiring manager's thumbs up or down on a candidate, recorded as a candidate note (only the HiringManager of the job may use it)")]
    public async Task<ActionResult<RecruiterNoteModel>> ExecuteReview([FromRoute, Required] Guid ticketId, [FromBody, Required] MobileReviewTicketModel model)
        => Ok(await mediator.Send(new ReviewRecruiterReviewCommand(ticketId, model)));
}
