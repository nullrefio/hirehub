using MediatR;
using Nullref.HireHub.Services.Core.Features.Integration.Commands;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Queries;

namespace Nullref.HireHub.IntegrationApi.Controllers;

/// <summary>
/// The applications an integration client submits (INTEGRATION-API-SPEC.md 6.5, Chunk 46e). The caller is the token's
/// client (IIntegrationClientContextService, filled by the middleware), never something in the body, and an application is
/// reachable only by the client that created it: another client's id, and any ticket a recruiter or the career site
/// created, is a 404 <c>application_not_found</c>. No automation fires for these applications (owner decision 2026-09-29).
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
public class ApplicationController(IMediator mediator) : IntegrationControllerBase
{
    internal const string ControllerMainPath = "applications";
    internal const string WithdrawBatchPath = $"~/api/v{{version:apiVersion}}/{ControllerMainPath}:withdraw";
    internal const string BatchPath = $"~/api/v{{version:apiVersion}}/{ControllerMainPath}:batch";

    [HttpPost(BatchPath)]
    [SwaggerOperation(Summary = "Submits up to 250 applications in one request (the only way to submit them), each create-once under its own externalId and independent of the others (one failing item does not fail the rest); always 200 with a per-item status (created, ignored for a repeat of an earlier submission, failed with a coded error); candidates may be inline and are shared by items of the same batch; an empty or oversized list is 422")]
    public async Task<ActionResult<IntegrationApplicationBatchResultModel>> ExecuteUpsertBatch([FromBody, Required] BatchUpsertIntegrationApplicationsModel model)
        => Ok(await mediator.Send(new UpsertBatchIntegrationApplicationCommand(model)));

    [HttpGet($"{{{nameof(externalId)}}}")]
    [SwaggerOperation(Summary = "Gets the current status of one application this client submitted; any other application is a 404 application_not_found")]
    public async Task<ActionResult<IntegrationApplicationModel>> Get([FromRoute, Required] string externalId)
        => Ok(await mediator.Send(new GetIntegrationApplicationQuery(externalId)));

    [HttpGet]
    [SwaggerOperation(Summary = "This client's applications as a change feed, oldest change first (a stage move counts as a change): updatedSince (inclusive), status, page (from 1), pageSize (default 50, max 200); nextUpdatedSince is the cursor for the next poll")]
    public async Task<ActionResult<IntegrationFeedModel<IntegrationApplicationModel>>> GetList([FromQuery] ListIntegrationApplicationsModel query)
        => Ok(await mediator.Send(new ListIntegrationApplicationQuery(query)));

    [HttpPost(WithdrawBatchPath)]
    [SwaggerOperation(Summary = "The candidates withdrew on the board: moves up to 250 applications to their pipeline's first Withdrawn stage (reason is kept on the stage transition), each independent of the others; always 200 with a per-item status (updated when moved, ignored when already hired, rejected or withdrawn, failed with a coded error such as application_not_found or no_withdrawn_stage); an empty or oversized list is 422")]
    public async Task<ActionResult<IntegrationApplicationBatchResultModel>> ExecuteWithdrawBatch([FromBody, Required] IntegrationApplicationWithdrawBatchModel model)
        => Ok(await mediator.Send(new WithdrawBatchIntegrationApplicationCommand(model)));
}
