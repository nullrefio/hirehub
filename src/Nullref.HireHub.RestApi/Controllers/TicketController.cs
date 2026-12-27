using MediatR;
using Nullref.HireHub.Services.Core;
using Nullref.HireHub.Services.Core.Features.Assignment.Commands;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Queries;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Models;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Queries;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Queries;
using Nullref.HireHub.Services.Core.Features.Email.Commands;
using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Queries;
using Nullref.HireHub.Services.Core.Features.Export.Models;
using Nullref.HireHub.Services.Core.Features.Export.Queries;
using Nullref.HireHub.Services.Core.Features.Geography.Models;
using Nullref.HireHub.Services.Core.Features.Geography.Queries;
using Nullref.HireHub.Services.Core.Features.Interview.Commands;
using Nullref.HireHub.Services.Core.Features.Interview.Models;
using Nullref.HireHub.Services.Core.Features.Interview.Queries;
using Nullref.HireHub.Services.Core.Features.Offer.Commands;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Queries;
using Nullref.HireHub.Services.Core.Features.Scorecard.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Queries;
using Nullref.HireHub.Services.Core.Features.Submittal.Commands;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Queries;
using Nullref.HireHub.Services.Core.Features.Ticket.Commands;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.TicketCompare.Models;
using Nullref.HireHub.Services.Core.Features.TicketCompare.Queries;
using Nullref.HireHub.Services.Core.Features.Ticket.Queries;
using Nullref.HireHub.Services.Core.Features.Workflow.Models;

namespace Nullref.HireHub.RestApi.Controllers;

[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class TicketController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "tickets";
    internal const string BoardPath = "board";
    internal const string BoardSignalsPath = "board/signals";
    internal const string GridPath = "grid";
    internal const string GridExportPath = "grid/export";
    internal const string ComparePath = "compare";
    internal const string FieldsPath = "fields";
    internal const string GhostedPath = "ghosted";
    internal const string StagePath = "stage";
    internal const string HistoryPath = "history";
    internal const string AvailableTransitionsPath = "available-transitions";
    internal const string CredentialReadinessPath = "credential-readiness";
    internal const string DistancePath = "distance";
    internal const string EmailsPath = "emails";
    internal const string InterviewPanelsPath = "interview-panels";
    internal const string CancelPath = "cancel";
    internal const string InterviewSlotOffersPath = "interview-slot-offers";
    internal const string ScorecardAttributeCoveragePath = "scorecard-attribute-coverage";
    internal const string OffersPath = "offers";
    internal const string SubmitPath = "submit";
    internal const string ApprovePath = "approve";
    internal const string RejectPath = "reject";
    internal const string ExtendPath = "extend";
    internal const string RescindPath = "rescind";
    internal const string PendingApprovalOffersPath = "pending-approval-offers";
    internal const string BulkPath = "bulk";
    internal const string MoveStagePath = "move-stage";
    internal const string BlockPath = "block";
    internal const string AssignmentPath = "assignment";
    internal const string SubmittalsPath = "submittals";
    internal const string DuplicatesPath = "duplicates";
    internal const string StatusPath = "status";
    internal const string EndEarlyPath = "end-early";
    internal const string EvaluationPath = "evaluation";
    internal const string ClearDoNotReturnPath = "clear-do-not-return";

    // Chunk 52e: GetBoard and GetBoardSignals take an optional savedViewId (the viewer's own or a tenant-shared view; anything else is a 404) and return
    // the same tickets for the same view.
    // Chunk 57b: both also take an optional clientId / facilityId (a link from the client page), ANDed with the saved view; they narrow the same tickets in both.
    // List/GetBoard have no single resource id, so job-scoping can only decide whether the
    // caller may reach the endpoint at all — TicketService.ApplyVisibility does the actual
    // per-row filtering (TIER0-CHUNK2-SPEC.md §5/§7).
    [HttpGet($"{BoardPath}")]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets the kanban board view of tickets")]
    public async Task<ActionResult<ListItemsModel<TicketModel>>> GetBoard([FromQuery] Guid? savedViewId = null, [FromQuery] Guid? clientId = null, [FromQuery] Guid? facilityId = null)
    {
        var query = new ListBoardTicketQuery(savedViewId, clientId, facilityId);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>The card signals for the board (Chunk 52a): one row per ticket <see cref="GetBoard"/> returns, keyed by TicketId, with
    /// stage time, interview, offer status, feedback, unread and flags. Same permission as the board; <c>savedViewId</c> (Chunk 52e) narrows it to the same tickets the filtered board returns; <c>colorMode</c> is the viewer's own colour mode (Chunk 52d), and only Rules makes the server evaluate the company colour rules; a signal the caller may not see
    /// (the scorecard tally, an offer's amount) is null or absent, decided on the server.</summary>
    [HttpGet($"{BoardSignalsPath}")]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets the card signals for the kanban board")]
    public async Task<ActionResult<ListItemsModel<BoardCardSignalsModel>>> GetBoardSignals([FromQuery] BoardCardColorModeConstants? colorMode = null, [FromQuery] Guid? savedViewId = null, [FromQuery] Guid? clientId = null, [FromQuery] Guid? facilityId = null)
    {
        var query = new ListSignalsBoardSignalsQuery(colorMode, savedViewId, clientId, facilityId);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>The pipeline grid (Chunk 59a): the board's tickets as flattened, sortable, paged rows with readiness, latest submittal, licence states, availability and custom fields. Same permission and the same tickets as the board for the same <c>savedViewId</c> /
    /// <c>clientId</c> / <c>facilityId</c> (job access, confidential jobs, hidden old closed cards); the other filters are the board's quick filters. A column the caller may not see is empty, decided on the server.</summary>
    [HttpGet($"{GridPath}")]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets a page of the pipeline grid")]
    public async Task<ActionResult<PaginatedResponseModel<TicketGridRowModel>>> GetGrid([FromQuery, Required] TicketGridQueryModel query)
    {
        var gridQuery = new ListTicketGridQuery(query);
        var result = await mediator.Send(gridQuery);
        return Ok(result);
    }

    /// <summary>The pipeline grid as a CSV file (Chunk 59c): every row of the same query <c>tickets/grid</c> takes (paging is ignored), in the comma separated <c>columns</c> asked for (blank = the grid's default columns). Same permission and the same tickets as the grid; a column the
    /// caller cannot see is left out. Audited as an export.</summary>
    [HttpGet($"{GridExportPath}")]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Downloads the pipeline grid as a CSV file")]
    public async Task<IActionResult> GetGridExport([FromQuery, Required] TicketGridExportQueryModel query)
        => CsvFile(await mediator.Send(new GetGridExportQuery(query)));

    /// <summary>Compare candidates (Chunk 63f): two to four tickets of the SAME job as side-by-side columns (readiness, licence states, availability, scorecard averages per attribute, submittal history, rate presented). <c>ticketIds</c> is repeated
    /// (<c>?ticketIds=a&amp;ticketIds=b</c>). Same permission and the same tickets as the board: a ticket the caller may not see is a 404; other jobs, fewer than two or more than four are a 422. What the caller may not see (rates, licence states, availability,
    /// scorecards) is left out on the server.</summary>
    [HttpGet($"{ComparePath}")]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Compares two to four candidates on the same job side by side")]
    public async Task<ActionResult<TicketCompareModel>> GetCompare([FromQuery, Required] TicketCompareQueryModel query)
        => Ok(await mediator.Send(new GetTicketCompareQuery(query)));

    /// <summary>The ghosted-tickets worklist (TIER0-CHUNK13-SPEC.md §0 Decisions 5/6) — a
    /// read-only view over data a ViewCandidates holder can already see ticket-by-ticket, no new
    /// permission (Decision 10). Empty when Company.GuaranteedOutcomeNotificationEnabled is
    /// false.</summary>
    [HttpGet($"{GhostedPath}")]
    [HasPermission(PermissionConstants.ViewCandidates)]
    [SwaggerOperation(Summary = "Gets the ghosted-tickets worklist")]
    public async Task<ActionResult<ListItemsModel<GhostedTicketModel>>> GetGhosted()
    {
        var query = new GetGhostedTicketsTicketQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets a paged list of tickets")]
    public async Task<ActionResult<PaginatedResponseModel<TicketModel>>> GetList([FromQuery, Required] TicketListQueryModel query)
    {
        var listQuery = new ListTicketQuery(query);
        var result = await mediator.Send(listQuery);
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [HasJobPermission(PermissionConstants.ViewKanbanBoard, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Gets a ticket by id")]
    public async Task<ActionResult<TicketModel>> Get([FromRoute, Required] Guid id)
    {
        var query = new GetTicketQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    // Create/Update/Delete stay on the plain tenant-wide check — a job-scoped actor creating or
    // editing tickets on their own job is a real future need, but CreateTicketModel/
    // UpdateTicketModel don't carry a route {id} to resolve a job id from before the body binds.
    // Known gap, not built around here (TIER0-CHUNK2-SPEC.md §6).
    [HttpPost]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Creates a ticket")]
    public async Task<ActionResult<TicketModel>> Create([FromBody, Required] CreateTicketModel model)
    {
        var command = new CreateTicketCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Updates a ticket by id")]
    public async Task<ActionResult<TicketModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] UpdateTicketModel model)
    {
        var command = new UpdateTicketCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Deletes a ticket by id")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        var command = new DeleteTicketCommand(id);
        await mediator.Send(command);
        return NoContent();
    }

    /// <summary>The core kanban-board operation — moves a ticket between pipeline stages. A
    /// dedicated, single-purpose endpoint (rather than folding the stage into the general
    /// Update) so the frontend's drag-and-drop handler has one obvious, minimal call to make,
    /// and so every stage change goes through the one path that writes history.</summary>
    [HttpPatch($"{{{nameof(id)}:guid}}/{StagePath}")]
    [HasJobPermission(PermissionConstants.MoveTicketStage, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Moves a ticket to a new pipeline stage")]
    public async Task<ActionResult<TicketModel>> ExecuteMoveStage([FromRoute, Required] Guid id, [FromBody, Required] MoveTicketStageModel model)
    {
        var command = new MoveStageTicketCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>The pipeline grid's in-place edit (Chunk 59a): changes the assignee, the blocked reason and / or custom field values, and nothing else (the body has no other field; the stage moves through the stage endpoint so the workflow rules run). Same permission and access rules as
    /// <see cref="ExecuteBlock"/> (EditCandidates; the ticket must be visible, else 404).</summary>
    [HttpPatch($"{{{nameof(id)}:guid}}/{FieldsPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Changes the assignee, blocked reason or custom fields of a ticket")]
    public async Task<ActionResult<TicketModel>> ExecutePatchFields([FromRoute, Required] Guid id, [FromBody, Required] PatchTicketFieldsModel model)
    {
        var command = new PatchFieldsTicketCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Marks a ticket blocked with a reason (Chunk 52c). Same permission as editing a ticket (EditCandidates, tenant-wide, the same
    /// known job-scoped gap as Create/Update above); the service additionally requires the ticket to be visible to the caller
    /// (job access and confidentiality), else 404. Audited as a Ticket Update. Does not stop or undo a stage move.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{BlockPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Marks a ticket as blocked, with a reason")]
    public async Task<ActionResult<TicketModel>> ExecuteBlock([FromRoute, Required] Guid id, [FromBody, Required] BlockTicketModel model)
    {
        var command = new BlockTicketCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Clears a ticket's blocked flag (Chunk 52c). Same permission and access rules as <see cref="ExecuteBlock"/>; clearing a ticket that is
    /// not blocked is a no-op that returns the ticket.</summary>
    [HttpDelete($"{{{nameof(id)}:guid}}/{BlockPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Clears a ticket's blocked flag")]
    public async Task<ActionResult<TicketModel>> ExecuteUnblock([FromRoute, Required] Guid id)
    {
        var command = new UnblockTicketCommand(id);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>The ticket's submittals (Chunk 58a), newest first, with the job's facility and client and the contact to pre-select. Same job-scoped ViewCandidates gate as GetHistory; a ticket with none is a 200 with no items. Presented rates are included
    /// only for a caller who holds ViewRates and are null otherwise.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{SubmittalsPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Gets the submittals of a ticket")]
    public async Task<ActionResult<TicketSubmittalsModel>> GetSubmittals([FromRoute, Required] Guid id)
    {
        var query = new ListForTicketSubmittalQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Has the candidate already been sent to this job's client (Chunk 58c)? The earlier submittals inside the company's ownership window, newest first, with the sentence to show ("Already submitted to Mercy Health by Devon Pike on 12 Sep
    /// (Ortiz ICU job)") and whether the company blocks it. Same job-scoped ViewCandidates gate as <see cref="GetSubmittals"/>; a ticket the caller may not see is a 404.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{SubmittalsPath}/{DuplicatesPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Checks whether the candidate was already submitted to this job's client")]
    public async Task<ActionResult<SubmittalDuplicateCheckModel>> GetSubmittalDuplicates([FromRoute, Required] Guid id)
    {
        var query = new CheckDuplicatesSubmittalQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Records by hand that the candidate was sent to a client contact (Chunk 58a). Same job-scoped gate as moving the ticket; the service requires the ticket to be visible (404 otherwise). A missing contact falls back to the facility's primary
    /// contact; 422 <c>contact_not_found</c> / <c>contact_inactive</c> / <c>contact_not_at_client</c>; rates need ViewRates (403 <c>view_rates_required</c>).</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{SubmittalsPath}")]
    [HasJobPermission(PermissionConstants.MoveTicketStage, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Records a submittal for a ticket")]
    public async Task<ActionResult<SubmittalModel>> ExecuteCreateSubmittal([FromRoute, Required] Guid id, [FromBody, Required] SubmittalDetailsModel model)
    {
        var command = new CreateSubmittalCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Records what the client said about a submittal: its new status and an optional note (Chunk 58a). Same gate as <see cref="ExecuteCreateSubmittal"/>; 404 for an unknown submittal.</summary>
    [HttpPut($"{{{nameof(id)}:guid}}/{SubmittalsPath}/{{{nameof(submittalId)}:guid}}/{StatusPath}")]
    [HasJobPermission(PermissionConstants.MoveTicketStage, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Updates the status of a submittal")]
    public async Task<ActionResult<SubmittalModel>> ExecuteUpdateSubmittalStatus([FromRoute, Required] Guid id, [FromRoute, Required] Guid submittalId, [FromBody, Required] UpdateSubmittalStatusModel model)
    {
        var command = new UpdateStatusSubmittalCommand(id, submittalId, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>The ticket's assignment record (Chunk 54a) with the one-click suggestion and whether the caller may record one. Same job-scoped ViewCandidates gate as GetHistory; a ticket
    /// without an assignment is a 200 with a null Assignment, not a 404. Rates and margin are included only for a caller who holds ViewRates, and are null otherwise.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{AssignmentPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Gets the assignment record of a ticket")]
    public async Task<ActionResult<TicketAssignmentModel>> GetAssignment([FromRoute, Required] Guid id)
    {
        var query = new GetForTicketAssignmentQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Records an assignment by hand for a Hired ticket (Chunk 54a), for when the job had no start date or duration to create one from. EditCandidates, tenant-wide (the same known
    /// job-scoped gap as Block); the service requires the ticket to be visible (404 otherwise), Hired (422 not_hired) and without an assignment (409 assignment_exists). Rate fields need ViewRates (403 otherwise).</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{AssignmentPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Records the assignment of a Hired ticket")]
    public async Task<ActionResult<AssignmentModel>> ExecuteCreateAssignment([FromRoute, Required] Guid id, [FromBody, Required] CreateAssignmentModel model)
    {
        var command = new CreateAssignmentCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Edits an assignment's facility, shift, start date, guaranteed hours and (with ViewRates) rates (Chunk 54a). Moving the end date later is Extend, not this; an ended-early or cancelled assignment is closed (422).</summary>
    [HttpPut($"{{{nameof(id)}:guid}}/{AssignmentPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Edits the assignment of a ticket")]
    public async Task<ActionResult<AssignmentModel>> ExecuteUpdateAssignment([FromRoute, Required] Guid id, [FromBody, Required] UpdateAssignmentModel model)
    {
        var command = new UpdateAssignmentCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Extends an assignment to a later end date and records the extension (Chunk 54a). Forward only (422 extend_not_forward).</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{AssignmentPath}/{ExtendPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Extends the assignment of a ticket")]
    public async Task<ActionResult<AssignmentModel>> ExecuteExtendAssignment([FromRoute, Required] Guid id, [FromBody, Required] ExtendAssignmentModel model)
    {
        var command = new ExtendAssignmentCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Ends a started assignment early on a given last day with a reason (Chunk 54a).</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{AssignmentPath}/{EndEarlyPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Ends the assignment of a ticket early")]
    public async Task<ActionResult<AssignmentModel>> ExecuteEndAssignmentEarly([FromRoute, Required] Guid id, [FromBody, Required] EndAssignmentEarlyModel model)
    {
        var command = new EndEarlyAssignmentCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Cancels an assignment that has not started yet (Chunk 54a); one that has started is ended early instead.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{AssignmentPath}/{CancelPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Cancels the assignment of a ticket")]
    public async Task<ActionResult<AssignmentModel>> ExecuteCancelAssignment([FromRoute, Required] Guid id, [FromBody, Required] CancelAssignmentModel model)
    {
        var command = new CancelAssignmentCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>The facility evaluations of the ticket's assignment (Chunk 67b): the staff row and, once 67b-2 is built, the client contact's, with the Do Not Return state and whether the caller may change it. Same job-scoped ViewCandidates gate as GetAssignment; a ticket without an assignment is a 200 with no items. Staff-only data.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{AssignmentPath}/{EvaluationPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Gets the facility evaluations of the assignment of a ticket")]
    public async Task<ActionResult<AssignmentEvaluationsModel>> GetAssignmentEvaluations([FromRoute, Required] Guid id)
    {
        var query = new ListForTicketAssignmentEvaluationQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Records or changes the staff evaluation of the assignment (Chunk 67b): rating 1-5, would the facility take them back, a note and Do Not Return. EditCandidates, tenant-wide; changing Do Not Return needs ManageDoNotReturn (403 manage_do_not_return_required, checked by the service). 422 no_assignment, not_started, facility_required.</summary>
    [HttpPut($"{{{nameof(id)}:guid}}/{AssignmentPath}/{EvaluationPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Records the facility evaluation of the assignment of a ticket")]
    public async Task<ActionResult<AssignmentEvaluationModel>> UpdateAssignmentEvaluation([FromRoute, Required] Guid id, [FromBody, Required] SaveAssignmentEvaluationModel model)
    {
        var command = new SaveAssignmentEvaluationCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Lifts an active Do Not Return with a reason (Chunk 67b). ManageDoNotReturn; 404 for an evaluation that is not on the ticket's assignment, 422 not_do_not_return when none is in force.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{AssignmentPath}/{EvaluationPath}/{{{nameof(evaluationId)}:guid}}/{ClearDoNotReturnPath}")]
    [HasPermission(PermissionConstants.ManageDoNotReturn)]
    [SwaggerOperation(Summary = "Lifts the Do Not Return on an evaluation")]
    public async Task<ActionResult<AssignmentEvaluationModel>> ExecuteClearDoNotReturn([FromRoute, Required] Guid id, [FromRoute, Required] Guid evaluationId, [FromBody, Required] ClearDoNotReturnModel model)
    {
        var command = new ClearDoNotReturnAssignmentEvaluationCommand(id, evaluationId, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>A ticket's stage history, oldest first — read from the append-only transition
    /// log. Rows flagged WasSkipped are synthetic, written when a stage was jumped over.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{HistoryPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Gets a ticket's stage transition history")]
    public async Task<ActionResult<ListItemsModel<TicketStageTransitionModel>>> GetHistory([FromRoute, Required] Guid id)
    {
        var query = new GetHistoryTicketQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Every stage reachable from a ticket's current one, with rule-based availability
    /// and reasons a caller-disabled stage is unavailable (TIER0-CHUNK16-SPEC.md §7/§8) — never
    /// omits a reachable stage, even one whose Condition-phase rules currently fail. Same
    /// job-scoped ViewCandidates read gate GetHistory already uses — this is a read of the
    /// ticket's own workflow state, not a pipeline-config surface.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{AvailableTransitionsPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Gets every stage reachable from a ticket's current stage, with rule-based availability")]
    public async Task<ActionResult<ListItemsModel<AvailableTransitionModel>>> GetAvailableTransitions([FromRoute, Required] Guid id)
    {
        var query = new GetAvailableTransitionsTicketQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>The ticket drawer's "Credentials for this job" checklist (Chunk 53a): each credential the ticket's job asks for, whether the candidate is ready for it
    /// (a verified credential that is valid on the job's dates) and why not. Same job-scoped ViewCandidates gate as GetHistory; names credential types and reasons only, never a
    /// document or its number.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{CredentialReadinessPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Gets the credential readiness checklist of a ticket")]
    public async Task<ActionResult<TicketCredentialChecklistModel>> GetCredentialReadiness([FromRoute, Required] Guid id)
    {
        var query = new GetChecklistCredentialReadinessQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Chunk 68a: how far the ticket's candidate lives from the job's facility (whole straight-line miles between ZIP centres), or why there is no number. Same job-scoped ViewCandidates gate as the credential checklist; names the home city and state, never a ZIP or coordinates.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{DistancePath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Gets how far the ticket's candidate lives from the job's facility")]
    public async Task<ActionResult<TicketDistanceModel>> GetDistance([FromRoute, Required] Guid id)
    {
        var query = new GetTicketDistanceGeographyQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Every email sent from this ticket, oldest first (TIER0-CHUNK9-SPEC.md §8) —
    /// same job-scoped read gate GetHistory already uses.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{EmailsPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Gets all emails sent from a ticket")]
    public async Task<ActionResult<ListItemsModel<TicketEmailModel>>> GetEmails([FromRoute, Required] Guid id)
    {
        var query = new ListTicketEmailQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Sends a candidate-facing email from this ticket — from a template or ad hoc — and
    /// records it (TIER0-CHUNK9-SPEC.md §0 Decision 7/§8). Plain [HasPermission(EditCandidates)],
    /// not [HasJobPermission], for now: a caller with only a job-scoped grant and no tenant-wide
    /// EditCandidates cannot send an email on their own job's tickets yet — the same known gap
    /// Services.Core/AGENTS.md's Chunk 2 section already documents for Create/Update on this
    /// controller, not newly introduced here.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{EmailsPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Sends a candidate-facing email from a ticket")]
    public async Task<ActionResult<TicketEmailModel>> ExecuteSendEmail([FromRoute, Required] Guid id, [FromBody, Required] SendTicketEmailModel model)
    {
        var command = new SendTicketEmailCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Every InterviewPanel on this ticket, oldest first (TIER0-CHUNK10-SPEC.md §7) —
    /// same job-scoped read gate GetHistory/GetEmails already use.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{InterviewPanelsPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Gets all interview panels on a ticket")]
    public async Task<ActionResult<ListItemsModel<InterviewPanelModel>>> GetInterviewPanels([FromRoute, Required] Guid id)
    {
        var query = new ListInterviewSchedulingQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Directly schedules an InterviewPanel on this ticket (TIER0-CHUNK10-SPEC.md §0
    /// Decision 9). Plain [HasPermission(EditCandidates)], not [HasJobPermission], for now: a
    /// caller with only a job-scoped grant and no tenant-wide EditCandidates cannot schedule an
    /// interview on their own job's tickets yet — the same known gap Services.Core/AGENTS.md's
    /// Chunk 2 section already documents for Create/Update on this controller, restated here, not
    /// newly introduced.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{InterviewPanelsPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Schedules an interview panel on a ticket")]
    public async Task<ActionResult<InterviewPanelModel>> CreateInterviewPanel([FromRoute, Required] Guid id, [FromBody, Required] SaveInterviewPanelModel model)
    {
        var command = new CreateInterviewSchedulingCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Reschedules/edits an existing InterviewPanel — same known Decision 9 gap as
    /// CreateInterviewPanel above.</summary>
    [HttpPut($"{{{nameof(id)}:guid}}/{InterviewPanelsPath}/{{{nameof(panelId)}:guid}}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Updates an interview panel on a ticket")]
    public async Task<ActionResult<InterviewPanelModel>> UpdateInterviewPanel([FromRoute, Required] Guid id, [FromRoute, Required] Guid panelId, [FromBody, Required] SaveInterviewPanelModel model)
    {
        var command = new UpdateInterviewSchedulingCommand(id, new UpdateInterviewSchedulingModel { PanelId = panelId, Panel = model });
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Cancels an InterviewPanel — same known Decision 9 gap as CreateInterviewPanel
    /// above.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{InterviewPanelsPath}/{{{nameof(panelId)}:guid}}/{CancelPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Cancels an interview panel on a ticket")]
    public async Task<ActionResult<InterviewPanelModel>> ExecuteCancelInterviewPanel([FromRoute, Required] Guid id, [FromRoute, Required] Guid panelId)
    {
        var command = new CancelInterviewSchedulingCommand(id, new CancelInterviewSchedulingModel { PanelId = panelId });
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Every InterviewSlotOffer on this ticket — same job-scoped read gate
    /// GetHistory/GetEmails already use.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{InterviewSlotOffersPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Gets all interview slot offers on a ticket")]
    public async Task<ActionResult<ListItemsModel<InterviewSlotOfferModel>>> GetInterviewSlotOffers([FromRoute, Required] Guid id)
    {
        var query = new ListInterviewSlotOfferQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Creates a self-scheduling InterviewSlotOffer on this ticket — same known
    /// Decision 9 gap as CreateInterviewPanel above.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{InterviewSlotOffersPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Creates a self-scheduling interview slot offer on a ticket")]
    public async Task<ActionResult<InterviewSlotOfferModel>> CreateInterviewSlotOffer([FromRoute, Required] Guid id, [FromBody, Required] SaveInterviewSlotOfferModel model)
    {
        var command = new CreateInterviewSlotOfferCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>Cancels an InterviewSlotOffer — same known Decision 9 gap as
    /// CreateInterviewPanel above.</summary>
    [HttpPost($"{{{nameof(id)}:guid}}/{InterviewSlotOffersPath}/{{{nameof(offerId)}:guid}}/{CancelPath}")]
    [HasPermission(PermissionConstants.EditCandidates)]
    [SwaggerOperation(Summary = "Cancels an interview slot offer on a ticket")]
    public async Task<ActionResult<InterviewSlotOfferModel>> ExecuteCancelInterviewSlotOffer([FromRoute, Required] Guid id, [FromRoute, Required] Guid offerId)
    {
        var command = new CancelInterviewSlotOfferCommand(id, new CancelInterviewSlotOfferModel { OfferId = offerId });
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>TIER0-CHUNK11-SPEC.md §0 Decision 5 — the focus-attribute coverage-count read,
    /// same job-scoped read gate GetHistory/GetEmails already use. excludeInterviewKitId lets
    /// the kit currently being edited exclude itself from its own coverage count.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{ScorecardAttributeCoveragePath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Gets scorecard attribute coverage counts for a ticket")]
    public async Task<ActionResult<ListItemsModel<ScorecardAttributeCoverageModel>>> GetScorecardAttributeCoverage([FromRoute, Required] Guid id, [FromQuery] Guid? excludeInterviewKitId)
    {
        var query = new GetAttributeCoverageInterviewKitQuery(id, new GetAttributeCoverageInterviewKitModel { ExcludeInterviewKitId = excludeInterviewKitId });
        var result = await mediator.Send(query);
        return Ok(result);
    }

    // TIER0-CHUNK11B-SPEC.md § 7 — unlike Chunk 9/10's ticket actions (which had no dedicated
    // permission to reuse and fell back to EditCandidates), FEATURES.md names dedicated permissions
    // for this surface: ExtendOffer gates the entire staff-side offer lifecycle before candidate
    // response, ApproveOffer gates only the approval step (Decision 5/11's separation of duties).

    /// <summary>Every Offer on this ticket, newest first — same job-scoped read gate
    /// GetHistory/GetEmails already use.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{OffersPath}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Gets all offers on a ticket")]
    public async Task<ActionResult<ListItemsModel<OfferModel>>> GetOffers([FromRoute, Required] Guid id)
    {
        var query = new ListOfferQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}/{OffersPath}/{{{nameof(offerId)}:guid}}")]
    [HasJobPermission(PermissionConstants.ViewCandidates, JobResourceKind.Ticket)]
    [SwaggerOperation(Summary = "Gets an offer by id on a ticket")]
    public async Task<ActionResult<OfferModel>> GetOffer([FromRoute, Required] Guid id, [FromRoute, Required] Guid offerId)
    {
        var query = new GetOfferQuery(id, new GetOfferModel { OfferId = offerId });
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{OffersPath}")]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Creates an offer on a ticket")]
    public async Task<ActionResult<OfferModel>> CreateOffer([FromRoute, Required] Guid id, [FromBody, Required] SaveOfferModel model)
    {
        var command = new CreateOfferCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}/{OffersPath}/{{{nameof(offerId)}:guid}}")]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Updates an offer on a ticket")]
    public async Task<ActionResult<OfferModel>> UpdateOffer([FromRoute, Required] Guid id, [FromRoute, Required] Guid offerId, [FromBody, Required] SaveOfferModel model)
    {
        var command = new UpdateOfferCommand(id, new UpdateOfferModel { OfferId = offerId, Offer = model });
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{OffersPath}/{{{nameof(offerId)}:guid}}/{SubmitPath}")]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Submits an offer for approval")]
    public async Task<ActionResult<OfferModel>> ExecuteSubmitOfferForApproval([FromRoute, Required] Guid id, [FromRoute, Required] Guid offerId)
    {
        var command = new SubmitForApprovalOfferCommand(id, new SubmitForApprovalOfferModel { OfferId = offerId });
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{OffersPath}/{{{nameof(offerId)}:guid}}/{ApprovePath}")]
    [HasPermission(PermissionConstants.ApproveOffer)]
    [SwaggerOperation(Summary = "Approves an offer")]
    public async Task<ActionResult<OfferModel>> ExecuteApproveOffer([FromRoute, Required] Guid id, [FromRoute, Required] Guid offerId)
    {
        var command = new ApproveOfferCommand(id, new ApproveOfferModel { OfferId = offerId });
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{OffersPath}/{{{nameof(offerId)}:guid}}/{RejectPath}")]
    [HasPermission(PermissionConstants.ApproveOffer)]
    [SwaggerOperation(Summary = "Rejects an offer")]
    public async Task<ActionResult<OfferModel>> ExecuteRejectOffer([FromRoute, Required] Guid id, [FromRoute, Required] Guid offerId, [FromBody, Required] RejectOfferModel model)
    {
        model.OfferId = offerId;
        var command = new RejectOfferCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{OffersPath}/{{{nameof(offerId)}:guid}}/{ExtendPath}")]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Extends an offer")]
    public async Task<ActionResult<OfferModel>> ExecuteExtendOffer([FromRoute, Required] Guid id, [FromRoute, Required] Guid offerId)
    {
        var command = new ExtendOfferCommand(id, new ExtendOfferModel { OfferId = offerId });
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{OffersPath}/{{{nameof(offerId)}:guid}}/{RescindPath}")]
    [HasPermission(PermissionConstants.ExtendOffer)]
    [SwaggerOperation(Summary = "Rescinds an offer")]
    public async Task<ActionResult<OfferModel>> ExecuteRescindOffer([FromRoute, Required] Guid id, [FromRoute, Required] Guid offerId, [FromBody, Required] RescindOfferModel model)
    {
        model.OfferId = offerId;
        var command = new RescindOfferCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    /// <summary>The tenant-wide offer-approvals queue (staff-facing follow-up, 2026-09-25) --
    /// every Offer currently PendingApproval, enriched with candidate/job context, so an approver
    /// does not have to open each ticket individually. ApproveOffer-gated, not
    /// [HasJobPermission]/[HasJobListPermission]: unlike GetOffers above (one already-resolved
    /// ticket) this spans every job at once, so IOfferService.ListPendingApproval itself applies
    /// the per-row job-confidentiality filter (same pattern GetGhostedTickets/Ghosted() above use
    /// for a different worklist).</summary>
    [HttpGet($"{PendingApprovalOffersPath}")]
    [HasPermission(PermissionConstants.ApproveOffer)]
    [SwaggerOperation(Summary = "Gets the tenant-wide offer-approvals queue")]
    public async Task<ActionResult<ListItemsModel<PendingApprovalOfferModel>>> GetPendingApprovalOffers()
    {
        var query = new ListPendingApprovalOfferQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>Moves a batch of tickets to the same target stage in one call — covers both bulk
    /// stage move AND bulk reject-with-template (TIER0-CHUNK14-SPEC.md §0 Decisions 3/4).
    /// [HasPermissionSkipValidate], not [HasJobPermission]/[HasPermission]: a batch can span
    /// tickets on different jobs with different job-scoped grants that no single route parameter
    /// can express, so authorization is instead checked PER TICKET inside
    /// TicketService.BulkMoveStage — a deliberate, documented exception to this project's usual
    /// controller-only authorization placement (Decision 4). Partial-success: see the returned
    /// per-ticket results, never a single all-or-nothing outcome.</summary>
    [HttpPost($"{BulkPath}/{MoveStagePath}")]
    [HasPermissionSkipValidate]
    [SwaggerOperation(Summary = "Moves a batch of tickets to a target stage in one call")]
    public async Task<ActionResult<ListItemsModel<BulkActionResultModel>>> ExecuteBulkMoveStage([FromBody, Required] BulkMoveStageModel model)
    {
        var command = new BulkMoveStageTicketCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }
}
