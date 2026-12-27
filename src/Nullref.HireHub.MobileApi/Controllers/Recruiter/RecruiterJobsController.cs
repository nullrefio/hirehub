using Nullref.HireHub.DataStorage.Domain.Types;
using MediatR;
using Nullref.HireHub.Hosting.Attributes;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Queries;

namespace Nullref.HireHub.MobileApi.Controllers.Recruiter;

/// <summary>The recruiter's jobs and their pipeline boards. The permissions are the web board's: ViewKanbanBoard, tenant-wide or through a job grant.</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[RequireStaffContext]
public class RecruiterJobsController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "recruiter/jobs";
    internal const string BoardPath = "board";

    [HttpGet]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "My open jobs (recruiter or any role on the job) with the number of candidates in each stage")]
    public async Task<ActionResult<ListItemsModel<RecruiterJobModel>>> GetList()
        => Ok(await mediator.Send(new ListRecruiterJobQuery()));

    [HttpGet($"{{{nameof(jobId)}:guid}}/{BoardPath}")]
    [HasJobPermission(PermissionConstants.ViewKanbanBoard, JobResourceKind.Job, nameof(jobId))]
    [SwaggerOperation(Summary = "The board of a job: stage tabs with counts and one page (25) of the cards of the selected stage (default: the first active stage)")]
    public async Task<ActionResult<RecruiterJobBoardModel>> GetBoard(
        [FromRoute, Required] Guid jobId, [FromQuery] Guid? stageId = null, [FromQuery] int page = 1)
        => Ok(await mediator.Send(new GetBoardRecruiterJobQuery(jobId, stageId, page)));
}
