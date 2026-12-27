using MediatR;
using Nullref.HireHub.Services.Core.Features.Integration.Commands;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Queries;

namespace Nullref.HireHub.IntegrationApi.Controllers;

/// <summary>
/// The jobs an integration client owns (INTEGRATION-API-SPEC.md 6.2, Chunk 46c). The caller is the token's client
/// (IIntegrationClientContextService, filled by the middleware), never something in the body, and a job of another client
/// or one HireHub created is a 404 <c>job_not_found</c>. There is no DELETE: a board ends a job with status
/// <c>Cancelled</c> or <c>Closed</c>, because HireHub keeps the requisition and its applicants.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
public class JobController(IMediator mediator) : IntegrationControllerBase
{
    internal const string ControllerMainPath = "jobs";
    internal const string BatchPath = $"~/api/v{{version:apiVersion}}/{ControllerMainPath}:batch";

    [HttpPost(BatchPath)]
    [SwaggerOperation(Summary = "Creates or fully replaces up to 250 jobs this client owns, each keyed by the client's own externalId, looked up and written together (the only way to write jobs: a few queries and one save per call); a payload older than the stored sourceUpdatedAt is ignored; always 200 with one result per item, in order (Created, Updated, Ignored or Failed with a coded error), so one bad job does not stop the rest; an empty or oversized list is 422")]
    public async Task<ActionResult<IntegrationJobBatchResultModel>> ExecuteUpsertBatch([FromBody, Required] BatchUpsertIntegrationJobsModel model)
        => Ok(await mediator.Send(new UpsertBatchIntegrationJobCommand(model)));

    [HttpGet($"{{{nameof(externalId)}}}")]
    [SwaggerOperation(Summary = "Gets one job this client owns; any other client's or HireHub's job is a 404 job_not_found")]
    public async Task<ActionResult<IntegrationJobModel>> Get([FromRoute, Required] string externalId)
        => Ok(await mediator.Send(new GetIntegrationJobQuery(externalId)));

    [HttpGet]
    [SwaggerOperation(Summary = "This client's jobs as a change feed, oldest change first: updatedSince (inclusive), status, page (from 1), pageSize (default 50, max 200); nextUpdatedSince is the cursor for the next poll")]
    public async Task<ActionResult<IntegrationFeedModel<IntegrationJobModel>>> GetList([FromQuery] ListIntegrationJobsModel query)
        => Ok(await mediator.Send(new ListIntegrationJobQuery(query)));
}
