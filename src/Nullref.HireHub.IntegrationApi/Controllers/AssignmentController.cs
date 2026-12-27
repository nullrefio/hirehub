using MediatR;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Queries;

namespace Nullref.HireHub.IntegrationApi.Controllers;

/// <summary>
/// The placements of the candidates an integration client submitted (Chunk 54a), read-only. The caller is the token's client
/// (IIntegrationClientContextService, filled by the middleware), never something in the body or the route, and a placement is listed only when its
/// application was submitted by that client: another client's, and any a recruiter or the career site created, never appears. Pay and bill rates,
/// facility and shift are never exposed. There is no write route: HireHub creates the placement when the application is hired and recruiters keep it up to date.
/// </summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
public class AssignmentController(IMediator mediator) : IntegrationControllerBase
{
    internal const string ControllerMainPath = "assignments";

    [HttpGet]
    [SwaggerOperation(Summary = "This client's placements as a change feed, oldest change first (an extension or an early end counts as a change): updatedSince (inclusive), status, page (from 1), pageSize (default 50, max 200); nextUpdatedSince is the cursor for the next poll. Read-only; no pay or bill rates")]
    public async Task<ActionResult<IntegrationFeedModel<IntegrationAssignmentModel>>> GetList([FromQuery] ListIntegrationAssignmentsModel query)
        => Ok(await mediator.Send(new ListIntegrationAssignmentQuery(query)));
}
