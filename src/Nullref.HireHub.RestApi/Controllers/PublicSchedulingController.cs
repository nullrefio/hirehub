using MediatR;
using Nullref.HireHub.Services.Core.Features.Interview.Commands;
using Nullref.HireHub.Services.Core.Features.Interview.Models;
using Nullref.HireHub.Services.Core.Features.Interview.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The anonymous public candidate self-scheduling API (TIER0-CHUNK10-SPEC.md §0 Decision 5/§7) —
/// keyed by an opaque per-offer Token instead of a jobId, same anonymous, tenant-scoped shape
/// PublicApplicationController already established: [AllowAnonymous] because there is no
/// authenticated caller at all; [HasPermissionSkipValidate] to satisfy the repo-wide "every
/// action opts in or explicitly out" validation (CONVENTIONS.md §9) without silently failing that
/// check. Reuses the existing "public-application" rate-limit policy rather than inventing a new
/// one — another anonymous candidate-facing write, same risk class as resume upload
/// (TIER0-CHUNK10-SPEC.md §0 Decision 5).
///
/// The "{tenantSlug}" route segment is consumed by PublicTenantResolutionMiddleware before any
/// action here runs, same as PublicApplicationController/PublicCareerSiteController.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{PublicPath}/{{tenantSlug}}/{ControllerMainPath}/{{token}}")]
[AllowAnonymous]
[HasPermissionSkipValidate]
[EnableRateLimiting("public-application")]
public class PublicSchedulingController(IMediator mediator) : ApiControllerBase
{
    internal const string PublicPath = "public";
    internal const string ControllerMainPath = "scheduling";
    internal const string SelectPath = "select";

    // Same local not-found workaround PublicApplicationController.GetQuestions already uses — no
    // global exception-to-HTTP-status mapping exists anywhere in this project (src/AGENTS.md
    // Known Gaps). ThrowIfNotFound() throws EntityNotFoundException, not
    // System.Collections.Generic.KeyNotFoundException. A wrong, expired, cancelled, or already-
    // fulfilled token all collapse to the same 404 — IInterviewSlotOfferService.GetByToken never
    // leaks which specific reason it failed for.
    [HttpGet]
    [SwaggerOperation(Summary = "Gets a public interview slot offer by its opaque token")]
    public async Task<ActionResult<PublicInterviewSlotOfferModel>> Get([FromRoute, Required] string token)
    {
        try
        {
            var query = new GetByTokenInterviewSlotOfferQuery(token);
            var result = await mediator.Send(query);
            return Ok(result);
        }
        catch (EntityNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost($"{SelectPath}")]
    [SwaggerOperation(Summary = "Selects an interview slot for a public offer by its opaque token")]
    public async Task<ActionResult<PublicInterviewConfirmationModel>> ExecuteSelect([FromRoute, Required] string token, [FromBody, Required] SelectInterviewSlotModel model)
    {
        try
        {
            var command = new SelectSlotInterviewSlotOfferCommand(token, model);
            var result = await mediator.Send(command);
            return Ok(result);
        }
        catch (EntityNotFoundException)
        {
            return NotFound();
        }
    }
}
