using MediatR;
using Nullref.HireHub.Services.Core.Features.Setup.Models;
using Nullref.HireHub.Services.Core.Features.Setup.Queries;
using Nullref.HireHub.Services.Core.Features.StarterSetup.Commands;
using Nullref.HireHub.Services.Core.Features.StarterSetup.Models;
using Nullref.HireHub.Services.Core.Features.StarterSetup.Queries;
using Nullref.HireHub.Services.Core.Features.StarterSetup.Utilities;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>First-run setup wizard status (NEW-FEATURES-PLAN.md Chunk 48) and the starter wizard's options and steps
/// (STARTER-WIZARD-PLAN.md). The wizard's other calls are the existing company, pipeline (templates), job and job-event
/// endpoints.</summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class SetupController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "setup";
    internal const string StatusPath = "status";
    internal const string StarterOptionsPath = "starter/options";
    internal const string StarterStepsPath = "starter/steps";

    [HttpGet($"{StatusPath}")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Gets how far the tenant has got through first-run setup")]
    public async Task<ActionResult<SetupStatusModel>> GetStatus()
    {
        var query = new GetStatusSetupQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{StarterOptionsPath}")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Gets the policy switches, optional roles and default-content groups the starter wizard offers")]
    public async Task<ActionResult<StarterOptionsModel>> GetStarterOptions()
    {
        var query = new GetOptionsStarterSetupQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost($"{StarterStepsPath}/{{{nameof(step)}}}")]
    [HasPermission(PermissionConstants.ManageCompanySettings)]
    [SwaggerOperation(Summary = "Runs one step of the starter wizard (policies, roles, emails, reasons, offers, fields, pipelines, automations, views); rows that already exist are skipped")]
    public async Task<ActionResult<StarterStepResultModel>> ExecuteRunStarterStep([FromRoute, Required] string step, [FromBody, Required] StarterSelectionModel model)
    {
        try
        {
            var command = new RunStepStarterSetupCommand(step, model);
            var result = await mediator.Send(command);
            return Ok(result);
        }
        catch (StarterSetupException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
