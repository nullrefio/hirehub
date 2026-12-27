using MediatR;
using Nullref.HireHub.Services.Core.Features.Offer.Commands;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The anonymous public offer accept/decline API (TIER0-CHUNK11B-SPEC.md §0 Decision 8/§7) —
/// keyed by an opaque per-offer Token instead of a jobId, same anonymous, tenant-scoped shape
/// PublicSchedulingController/PublicApplicationController already established: [AllowAnonymous]
/// because there is no authenticated caller at all; [HasPermissionSkipValidate] to satisfy the
/// repo-wide "every action opts in or explicitly out" validation (CONVENTIONS.md §9) without
/// silently failing that check. Reuses the existing "public-application" rate-limit policy rather
/// than inventing a new one — another anonymous candidate-facing write, same risk class as
/// self-scheduling (TIER0-CHUNK10-SPEC.md §0 Decision 5).
///
/// The "{tenantSlug}" route segment is consumed by PublicTenantResolutionMiddleware before any
/// action here runs, same as every other public controller.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{PublicPath}/{{tenantSlug}}/{ControllerMainPath}/{{token}}")]
[AllowAnonymous]
[HasPermissionSkipValidate]
[EnableRateLimiting("public-application")]
public class PublicOfferController(IMediator mediator) : ApiControllerBase
{
    internal const string PublicPath = "public";
    internal const string ControllerMainPath = "offers";
    internal const string AcceptPath = "accept";
    internal const string DeclinePath = "decline";

    // Same local not-found workaround PublicApplicationController/PublicSchedulingController
    // already use — no global exception-to-HTTP-status mapping exists anywhere in this project
    // (src/AGENTS.md Known Gaps). ThrowIfNotFound() throws EntityNotFoundException, not
    // System.Collections.Generic.KeyNotFoundException. A wrong token, a not-yet-Extended offer,
    // and an already-resolved (Accepted/Declined/Rescinded) offer all collapse to the same 404 —
    // IOfferService.GetByToken never leaks which specific reason it failed for.
    [HttpGet]
    [SwaggerOperation(Summary = "Gets a public offer by its opaque token")]
    public async Task<ActionResult<PublicOfferModel>> Get([FromRoute, Required] string token)
    {
        try
        {
            var query = new GetByTokenOfferQuery(token);
            var result = await mediator.Send(query);
            return Ok(result);
        }
        catch (EntityNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost($"{AcceptPath}")]
    [SwaggerOperation(Summary = "Accepts a public offer by its opaque token")]
    public async Task<ActionResult<PublicOfferModel>> ExecuteAccept([FromRoute, Required] string token, [FromBody, Required] AcceptOfferModel model)
    {
        try
        {
            var command = new AcceptOfferCommand(token, model);
            var result = await mediator.Send(command);
            return Ok(result);
        }
        catch (EntityNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost($"{DeclinePath}")]
    [SwaggerOperation(Summary = "Declines a public offer by its opaque token")]
    public async Task<ActionResult<PublicOfferModel>> ExecuteDecline([FromRoute, Required] string token, [FromBody, Required] DeclineOfferModel model)
    {
        try
        {
            var command = new DeclineOfferCommand(token, model);
            var result = await mediator.Send(command);
            return Ok(result);
        }
        catch (EntityNotFoundException)
        {
            return NotFound();
        }
    }
}
