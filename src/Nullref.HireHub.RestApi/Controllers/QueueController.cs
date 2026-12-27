using MediatR;
using Nullref.HireHub.Services.Core.Features.Queue.Models;
using Nullref.HireHub.Services.Core.Features.Queue.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The Queues page (Chunk 60b, AGENCY-WORKFLOW-PLAN.md): "what needs me, most urgent first?". Seven fixed queues, each one rule on data HireHub already has, plus the saved views a user pinned as custom queues. Same gate as the board (job-scoped
/// ViewKanbanBoard) and the same visibility: the service returns only tickets the caller may see (job access, confidential jobs). Credentials expiring and Ending soon are about the clinician and need ViewCandidates tenant-wide; without it they are left
/// out of the counts and are a 404 here. Never carries a rate.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class QueueController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "queues";
    internal const string CountsPath = "counts";
    internal const string ViewsPath = "views";

    /// <summary>The live count of every queue the caller may work, in display order, and of each saved view they pinned. <c>mine</c> keeps the caller's own tickets (assigned to them, or on a job they run); <c>clientId</c> one client's. Every count is the
    /// length of the matching list.</summary>
    [HttpGet(CountsPath)]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets the live count of every queue")]
    public async Task<ActionResult<QueueCountsModel>> GetCounts([FromQuery] bool mine = false, [FromQuery] Guid? clientId = null)
        => Ok(await mediator.Send(new GetCountsQueueQuery(mine, clientId)));

    /// <summary>A page of one queue's tickets, earliest due time first: the pipeline grid's row plus the due time, its state and one sentence saying why the ticket is in the queue.</summary>
    [HttpGet($"{{{nameof(kind)}}}")]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets a page of one queue")]
    public async Task<ActionResult<PaginatedResponseModel<QueueItemModel>>> GetList([FromRoute, Required] QueueKindConstants kind, [FromQuery, Required] QueueListQueryModel query)
        => Ok(await mediator.Send(new ListQueueQuery(kind, query)));

    /// <summary>A page of the tickets of a saved view the caller pinned as a custom queue, in the same order and shape. A view that is not theirs or not pinned is a 404.</summary>
    [HttpGet($"{ViewsPath}/{{{nameof(savedViewId)}:guid}}")]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets a page of a pinned saved view queue")]
    public async Task<ActionResult<PaginatedResponseModel<QueueItemModel>>> GetSavedView([FromRoute, Required] Guid savedViewId, [FromQuery, Required] QueueListQueryModel query)
        => Ok(await mediator.Send(new ListSavedViewQueueQuery(savedViewId, query)));
}
