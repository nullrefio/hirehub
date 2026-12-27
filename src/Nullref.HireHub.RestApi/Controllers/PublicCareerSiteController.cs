using MediatR;
using Nullref.HireHub.Services.Core.Features.PublicCareerSite.Models;
using Nullref.HireHub.Services.Core.Features.PublicCareerSite.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// The anonymous career-site API (TIER0-CHUNK6-SPEC.md §0 Decisions 9/10) — every action carries
/// both [AllowAnonymous] (same attribute TenantController.Create already uses) and
/// [HasPermissionSkipValidate], for two different reasons: [AllowAnonymous] because there is no
/// authenticated caller at all on this route (IUserContextService.UserId is never set here,
/// only TenantId — via PublicTenantResolutionMiddleware, not a JWT claim);
/// [HasPermissionSkipValidate] to satisfy the repo-wide "every action opts in or explicitly out"
/// validation (CONVENTIONS.md §9) without silently failing that check. Contrast with
/// SavedViewController (TIER0-CHUNK5-SPEC.md), which still requires an authenticated caller and
/// opts out only because ownership is the check — this controller has no caller to check at all.
///
/// The "{tenantSlug}" route segment is consumed by PublicTenantResolutionMiddleware before any
/// action here runs (it sets IUserContextService.TenantId from it) — no action parameter binds
/// it, since nothing here needs the raw string once TenantId is resolved.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}/{{tenantSlug}}")]
[AllowAnonymous]
[HasPermissionSkipValidate]
[EnableRateLimiting("public-career-site")]
public class PublicCareerSiteController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "public";
    internal const string JobsPath = "jobs";
    internal const string CompanyPath = "company";
    internal const string FeedXmlPath = "feed.xml";

    [HttpGet($"{JobsPath}")]
    [SwaggerOperation(Summary = "Gets the list of published jobs for the tenant's public career site")]
    public async Task<ActionResult<ListItemsModel<PublicJobModel>>> GetListJobs()
    {
        var query = new ListJobsPublicCareerSiteQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{JobsPath}/{{{nameof(jobId)}:guid}}")]
    [SwaggerOperation(Summary = "Gets a published job by id for the tenant's public career site")]
    public async Task<ActionResult<PublicJobDetailModel>> GetJob([FromRoute, Required] Guid jobId)
    {
        // No global exception-to-HTTP-status mapping exists anywhere in this project (confirmed
        // while implementing this chunk — every ThrowIfNotFound() call site across the whole API
        // relies on one, and none exists; flagged in src/AGENTS.md's Known Gaps rather than
        // fixed here, since a proper fix is a cross-cutting RestApi concern, not scoped to this
        // chunk). Caught locally so this specific, newly-added public endpoint returns a real
        // 404 rather than an unhandled exception either way.
        //
        // Nullref.Common.ModelBases's ThrowIfNotFound() throws EntityNotFoundException, not the
        // System.Collections.Generic.KeyNotFoundException this catch originally (and wrongly)
        // assumed — a real dotnet test run against this chunk's own new test caught the mismatch
        // (the catch below silently never fired, so GetJob would have 500'd on every not-found
        // case instead of 404ing). See src/AGENTS.md and Services.Core/AGENTS.md.
        try
        {
            var query = new GetJobPublicCareerSiteQuery(jobId);
            var result = await mediator.Send(query);
            return Ok(result);
        }
        catch (EntityNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpGet($"{CompanyPath}")]
    [SwaggerOperation(Summary = "Gets the company profile for the tenant's public career site")]
    public async Task<ActionResult<PublicCompanyModel>> GetCompany()
    {
        var query = new GetCompanyPublicCareerSiteQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{FeedXmlPath}")]
    [SwaggerOperation(Summary = "Gets the job feed as XML for the tenant's public career site")]
    public async Task<ContentResult> GetFeed()
    {
        var query = new GetFeedXmlPublicCareerSiteQuery();
        var result = await mediator.Send(query);
        return Content(result, "application/xml");
    }
}
