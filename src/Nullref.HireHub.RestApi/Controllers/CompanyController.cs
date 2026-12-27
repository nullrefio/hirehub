using MediatR;
using Nullref.HireHub.Services.Core.Features.Company.Commands;
using Nullref.HireHub.Services.Core.Features.Company.Models;
using Nullref.HireHub.Services.Core.Features.Company.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class CompanyController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "company";

    [HttpGet]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Gets the tenant's company settings")]
    public async Task<ActionResult<CompanyModel>> Get()
    {
        var query = new GetCompanyQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPut]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Updates the tenant's company settings")]
    public async Task<ActionResult<CompanyModel>> Update([FromBody, Required] UpdateCompanyModel model)
    {
        var command = new UpdateCompanyCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }
}
