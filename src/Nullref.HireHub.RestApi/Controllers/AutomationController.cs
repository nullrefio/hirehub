using MediatR;
using Nullref.HireHub.Services.Core.Features.Automation.Commands;
using Nullref.HireHub.Services.Core.Features.Automation.Models;
using Nullref.HireHub.Services.Core.Features.Automation.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// CRUD over AutomationRule/AutomationAction, plus a per-rule run/audit-log read
/// (TIER0-CHUNK17-SPEC.md §8, Session 5). Every action — including ListRuns — is gated on
/// ManageAutomations: ListRuns is a read of a rule's own execution history, not general
/// candidate/ticket data, but an AutomationRun's ActionResults/Error can reveal exactly what a
/// rule does (which email template, which stage, which custom field), so it is part of the
/// configuration surface's own blast radius rather than the "config CRUD vs. read of what
/// happened" split TicketController.GetAvailableTransitions draws against ViewCandidates
/// (§8's own explicit instruction) — kept under ManageAutomations here instead.
///
/// IAutomationService's interface methods carry [QueryMethod]/[CommandMethod]
/// (Nullref.Analyzers.CommandQueryGenerator) so this controller can call it through IMediator the
/// same way every other controller in this project calls its own feature service — WorkflowService
/// (TIER0-CHUNK16-SPEC.md) is the closest structural precedent (small CRUD object graph, one
/// permission gate) and PipelineController's Transitions/Rules/Effects actions are the pattern
/// this controller's own actions/runs actions mirror. AutomationService.cs (Session 3) did not
/// carry these attributes yet — this session added them (a small, in-scope addition; Session 3's
/// own file needed no other change) since a controller cannot be written against a plain
/// interface method with no generated Command/Query to dispatch. Flagged here the way every
/// other session in this chunk flags its own deviations, since the spec's own §8 text does not
/// mention the generator by name.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class AutomationController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "automations";
    internal const string ActionsPath = "actions";
    internal const string RunsPath = "runs";

    [HttpGet]
    [HasPermission(PermissionConstants.ManageAutomations)]
    [SwaggerOperation(Summary = "Gets a paged list of automation rules")]
    public async Task<ActionResult<PaginatedResponseModel<AutomationRuleModel>>> GetList([FromQuery, Required] AutomationRuleQueryModel query)
    {
        var result = await mediator.Send(new ListAutomationQuery(query));
        return Ok(result);
    }

    [HttpPost]
    [HasPermission(PermissionConstants.ManageAutomations)]
    [SwaggerOperation(Summary = "Creates an automation rule")]
    public async Task<ActionResult<AutomationRuleModel>> Create([FromBody, Required] CreateAutomationRuleModel model)
    {
        var result = await mediator.Send(new CreateAutomationCommand(model));
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageAutomations)]
    [SwaggerOperation(Summary = "Gets an automation rule by id")]
    public async Task<ActionResult<AutomationRuleModel>> Get([FromRoute, Required] Guid id)
    {
        var result = await mediator.Send(new GetAutomationQuery(id));
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageAutomations)]
    [SwaggerOperation(Summary = "Updates an automation rule by id")]
    public async Task<ActionResult<AutomationRuleModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] UpdateAutomationRuleModel model)
    {
        var result = await mediator.Send(new UpdateAutomationCommand(id, model));
        return Ok(result);
    }

    [HttpDelete($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManageAutomations)]
    [SwaggerOperation(Summary = "Deletes an automation rule by id, cascading its actions and run history")]
    public async Task<IActionResult> Delete([FromRoute, Required] Guid id)
    {
        await mediator.Send(new DeleteAutomationCommand(id));
        return NoContent();
    }

    [HttpPost($"{{{nameof(automationRuleId)}:guid}}/{ActionsPath}")]
    [HasPermission(PermissionConstants.ManageAutomations)]
    [SwaggerOperation(Summary = "Adds an action to an automation rule")]
    public async Task<ActionResult<AutomationActionModel>> ExecuteAddAction([FromRoute, Required] Guid automationRuleId, [FromBody, Required] CreateAutomationActionModel model)
    {
        var result = await mediator.Send(new AddActionAutomationCommand(automationRuleId, model));
        return Ok(result);
    }

    [HttpPut($"{ActionsPath}/{{{nameof(actionId)}:guid}}")]
    [HasPermission(PermissionConstants.ManageAutomations)]
    [SwaggerOperation(Summary = "Updates an automation action by id")]
    public async Task<ActionResult<AutomationActionModel>> UpdateAction([FromRoute, Required] Guid actionId, [FromBody, Required] UpdateAutomationActionModel model)
    {
        var result = await mediator.Send(new UpdateActionAutomationCommand(actionId, model));
        return Ok(result);
    }

    [HttpDelete($"{ActionsPath}/{{{nameof(actionId)}:guid}}")]
    [HasPermission(PermissionConstants.ManageAutomations)]
    [SwaggerOperation(Summary = "Deletes an automation action by id")]
    public async Task<IActionResult> DeleteAction([FromRoute, Required] Guid actionId)
    {
        await mediator.Send(new DeleteActionAutomationCommand(actionId));
        return NoContent();
    }

    [HttpGet($"{{{nameof(automationRuleId)}:guid}}/{RunsPath}")]
    [HasPermission(PermissionConstants.ManageAutomations)]
    [SwaggerOperation(Summary = "Gets a paged list of an automation rule's runs (its execution/audit history)")]
    public async Task<ActionResult<PaginatedResponseModel<AutomationRunModel>>> GetListRuns([FromRoute, Required] Guid automationRuleId, [FromQuery, Required] AutomationRunQueryModel query)
    {
        var result = await mediator.Send(new ListRunsAutomationQuery(automationRuleId, query));
        return Ok(result);
    }
}
