using Moq;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.PublicCareerSite.Queries;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// PublicCareerSiteController (AGENTS.md Chunk 6) — [AllowAnonymous] + [HasPermissionSkipValidate]
/// on every action, no JWT/permission of any kind. No .WithPermission()/.WithInvalidAuthorizationHeader()
/// calls anywhere in this file: these requests carry no auth-related header at all, which is the
/// actual anonymous shape these routes are meant to prove works.
///
/// Fixture note: PublicTenantResolutionMiddleware resolves "{tenantSlug}" against
/// AdminDataContext.Tenant (Slug + IsCreated) and sets IUserContextService.TenantId from whatever
/// row it finds — but CustomWebApplicationFactory's DB swap ALWAYS resolves
/// TenantDataContextType/DbContextOptions&lt;TenantDataContextType&gt; against the ONE fixed
/// CustomWebApplicationFactory.TenantId regardless of what TenantId the middleware just set (see
/// CustomWebApplicationFactory's own doc comment). So the seeded Admin Tenant row's own Id does
/// NOT need to equal _factory.TenantId for a valid-slug request to reach the right (only) seeded
/// tenant database — only Slug + IsCreated matter for the middleware's own lookup to succeed.
/// </summary>
public class PublicCareerSiteControllerIT : IntegrationTestBase
{
    private const string ValidSlug = "acme-test";

    public PublicCareerSiteControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
        SeedTenant();
    }

    private void SeedTenant()
    {
        using var context = AdminDataContextType.Create(_factory.AdminOptions);
        if (context.Tenant.Any(x => x.Slug == ValidSlug))
            return;

        context.Tenant.Add(new AdminEntity.Tenant { Name = "Acme Test Co", Slug = ValidSlug, IsCreated = true });
        context.SaveChanges();
    }

    private static TestUrl DomainPath(string slug) => BaseUrl()
        .Add(PublicCareerSiteController.ControllerMainPath)
        .Add(slug);

    private TenantEntity.Job CreatePostedJob()
    {
        using var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var job = new TenantEntity.Job
        {
            Title = "Staff Engineer",
            PipelineId = pipelineId,
            IsPosted = true,
            IsOpen = true,
            IsConfidential = false,
            PostedAt = DateTime.UtcNow,
        };
        context.Job.Add(job);
        context.SaveChanges();
        return job;
    }

    [Fact]
    public async Task ListJobs_ValidSlug_ReturnsOk()
    {
        CreatePostedJob();

        var response = await CreateGetRequest($"{DomainPath(ValidSlug)}/{PublicCareerSiteController.JobsPath}")
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task ListJobs_UnknownSlug_ReturnsNotFound()
    {
        var response = await CreateGetRequest($"{DomainPath("no-such-tenant")}/{PublicCareerSiteController.JobsPath}")
            .SendAsync(_client);

        await AssertNotFoundRouteResponse(response);
    }

    [Fact]
    public async Task GetJob_ForAPostedJob_ReturnsOk()
    {
        var job = CreatePostedJob();

        var response = await CreateGetRequest($"{DomainPath(ValidSlug)}/{PublicCareerSiteController.JobsPath}/{job.Id}")
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetJob_UnknownJobId_ReturnsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetJobPublicCareerSiteQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException(nameof(PublicCareerSiteController)));

        var response = await CreateGetRequest($"{DomainPath(ValidSlug)}/{PublicCareerSiteController.JobsPath}/{Guid.NewGuid()}")
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task GetCompany_ValidSlug_ReturnsOk()
    {
        // PublicCareerSiteService.GetCompany never throws even with no Company row seeded (it
        // falls back to an empty PublicCompanyModel) — confirmed by reading the service source —
        // so no Company fixture is needed for this to be a genuine 200.
        var response = await CreateGetRequest($"{DomainPath(ValidSlug)}/{PublicCareerSiteController.CompanyPath}")
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetCompany_UnknownSlug_ReturnsNotFound()
    {
        var response = await CreateGetRequest($"{DomainPath("no-such-tenant")}/{PublicCareerSiteController.CompanyPath}")
            .SendAsync(_client);

        await AssertNotFoundRouteResponse(response);
    }

    [Fact]
    public async Task GetFeed_ValidSlug_ReturnsOkXml()
    {
        CreatePostedJob();

        _mediator.Setup(x => x.Send(It.IsAny<GetFeedXmlPublicCareerSiteQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("<rss></rss>");

        var response = await CreateGetRequest($"{DomainPath(ValidSlug)}/{PublicCareerSiteController.FeedXmlPath}")
            .SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/xml", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task GetFeed_UnknownSlug_ReturnsNotFound()
    {
        var response = await CreateGetRequest($"{DomainPath("no-such-tenant")}/{PublicCareerSiteController.FeedXmlPath}")
            .SendAsync(_client);

        await AssertNotFoundRouteResponse(response);
    }
}
