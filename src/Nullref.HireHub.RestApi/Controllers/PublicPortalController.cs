using MediatR;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The anonymous public candidate status portal (TIER0-CHUNK13-SPEC.md §0 Decision 1/2/§7) —
/// keyed by an opaque per-Ticket Token, no candidate authentication of any kind, same shape
/// PublicOfferController/PublicSchedulingController already established: [AllowAnonymous]
/// because there is no authenticated caller at all; [HasPermissionSkipValidate] to satisfy the
/// repo-wide "every action opts in or explicitly out" validation (CONVENTIONS.md §9) without
/// silently failing that check. Reuses the existing "public-application" rate-limit policy
/// rather than inventing a new one — another anonymous, candidate-facing read, same risk class
/// as self-scheduling/offer accept-decline (TIER0-CHUNK10-SPEC.md §0 Decision 5).
///
/// The "{tenantSlug}" route segment is consumed by PublicTenantResolutionMiddleware before any
/// action here runs, same as every other public controller.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{PublicPath}/{{tenantSlug}}/{ControllerMainPath}/{{token}}")]
[AllowAnonymous]
[HasPermissionSkipValidate]
[EnableRateLimiting("public-application")]
public class PublicPortalController(IMediator mediator) : ApiControllerBase
{
    internal const string PublicPath = "public";
    internal const string ControllerMainPath = "portal";

    // Same local not-found workaround PublicApplicationController/PublicSchedulingController/
    // PublicOfferController already use — no global exception-to-HTTP-status mapping exists
    // anywhere in this project (src/AGENTS.md Known Gaps). A wrong token collapses to a plain
    // 404 with no distinguishing detail.
    [HttpGet]
    [SwaggerOperation(Summary = "Gets a candidate's public application status by their opaque token")]
    public async Task<ActionResult<PublicTicketStatusModel>> Get([FromRoute, Required] string token)
    {
        try
        {
            var query = new GetPublicStatusTicketQuery(token);
            var result = await mediator.Send(query);
            return Ok(result);
        }
        catch (EntityNotFoundException)
        {
            return NotFound();
        }
    }
}
