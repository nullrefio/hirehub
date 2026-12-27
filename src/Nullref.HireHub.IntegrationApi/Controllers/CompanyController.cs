using MediatR;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Queries;

namespace Nullref.HireHub.IntegrationApi.Controllers;

/// <summary>The tenant's public company profile for "Posted by ..." branding (INTEGRATION-API-SPEC.md 6.1, Chunk 46c).</summary>
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
public class CompanyController(IMediator mediator) : IntegrationControllerBase
{
    internal const string ControllerMainPath = "company";

    [HttpGet]
    [SwaggerOperation(Summary = "The company's public profile: name, website, logo, primary colour, headline and career-site URL")]
    public async Task<ActionResult<IntegrationCompanyModel>> Get()
        => Ok(await mediator.Send(new GetIntegrationCompanyQuery()));
}
