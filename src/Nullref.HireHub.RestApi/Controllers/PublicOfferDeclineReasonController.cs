using MediatR;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The anonymous public offer-decline-reason catalog read (TIER0-CHUNK11B-SPEC.md §0 Decision 11
/// follow-up) — lets the candidate-facing offer decline page (PublicOfferController.Decline)
/// offer a reason picker instead of posting no reason at all. A separate controller from
/// PublicOfferController because that controller's [Route] template bakes "{token}" into every
/// action, and this read has no token to key off — same tenant-scoped, no-token shape
/// PublicCareerSiteController already established for ListJobs/GetJob.
///
/// [AllowAnonymous] because there is no authenticated caller at all; [HasPermissionSkipValidate]
/// to satisfy the repo-wide "every action opts in or explicitly out" validation (CONVENTIONS.md
/// §9) without silently failing that check. Reuses the existing "public-application" rate-limit
/// policy rather than inventing a new one — same risk class as the rest of the public
/// offer/scheduling/portal surface (TIER0-CHUNK10-SPEC.md §0 Decision 5).
///
/// Reuses IOfferDeclineReasonService.List() as-is (already the ExtendOffer-gated admin CRUD
/// controller's own method) and just unwraps its ListItemsModel — no new service method, since
/// the underlying query is identical and TenantContext is already scoped to the "{tenantSlug}" in
/// the route via PublicTenantResolutionMiddleware, the same way every other public controller
/// here gets its tenant scoping. Exposes only Id/Name (OfferDeclineReasonModel) — nothing
/// sensitive — to an anonymous caller holding a valid offer link for this tenant.
///
/// The "{tenantSlug}" route segment is consumed by PublicTenantResolutionMiddleware before any
/// action here runs, same as every other public controller.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{PublicPath}/{{tenantSlug}}/{ControllerMainPath}")]
[AllowAnonymous]
[HasPermissionSkipValidate]
[EnableRateLimiting("public-application")]
public class PublicOfferDeclineReasonController(IMediator mediator) : ApiControllerBase
{
    internal const string PublicPath = "public";
    internal const string ControllerMainPath = "offer-decline-reasons";

    [HttpGet]
    [SwaggerOperation(Summary = "Gets the list of offer decline reasons a candidate can choose from when declining a public offer")]
    public async Task<ActionResult<ListItemsModel<OfferDeclineReasonModel>>> GetList()
    {
        var query = new ListOfferDeclineReasonQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }
}
