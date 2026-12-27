using MediatR;
using Nullref.HireHub.Services.Core.Features.Export.Queries;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The Submittals list (Chunk 58b, AGENCY-WORKFLOW-PLAN.md): every candidate sent to a client, across jobs. A single ticket's submittals, and recording one, stay on <c>tickets/{id}/submittals</c> (58a).
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class SubmittalController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "submittals";
    internal const string ExportPath = "export";

    /// <summary>A page of submittals: candidate, job, facility, client, contact, when sent, days waiting and status, with the "No reply" flag for those the client has not answered within <c>Company.SubmittalFeedbackHours</c>.
    /// Filters (all optional, ANDed): <c>mine</c>, <c>awaiting</c> (still waiting, any age), <c>noReply</c> (waiting longer than the window), <c>status</c>, <c>clientId</c>, <c>from</c> (inclusive) and <c>to</c> (exclusive) on the
    /// day sent, and <c>search</c>. Same visibility as the board: the job-scoped ViewKanbanBoard gate lets the caller in, and the service returns only the tickets they may see (a confidential job is left out for someone who cannot see
    /// it). Never carries a rate.</summary>
    [HttpGet]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets a page of submittals across jobs, with the awaiting-client flag")]
    public async Task<ActionResult<PaginatedResponseModel<SubmittalListItemModel>>> GetList([FromQuery, Required] SubmittalListQueryModel query)
        => Ok(await mediator.Send(new ListSubmittalQuery(query)));

    /// <summary>Every submittal of the list's filters (paging is ignored) as a CSV file. Same gate and visibility as the list. The presented bill and pay rates are columns only for a caller who holds ViewRates. Audited as an export.</summary>
    [HttpGet(ExportPath)]
    [HasJobListPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Downloads the submittals list as a CSV file")]
    public async Task<IActionResult> GetExport([FromQuery, Required] SubmittalListQueryModel query)
        => CsvFile(await mediator.Send(new GetSubmittalsExportQuery(query)));
}
