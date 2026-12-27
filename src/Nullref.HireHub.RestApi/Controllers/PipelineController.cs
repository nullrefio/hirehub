using MediatR;
using Nullref.HireHub.Services.Core.Features.Pipeline.Commands;
using Nullref.HireHub.Services.Core.Features.Pipeline.Models;
using Nullref.HireHub.Services.Core.Features.Pipeline.Queries;
using Nullref.HireHub.Services.Core.Features.Workflow.Commands;
using Nullref.HireHub.Services.Core.Features.Workflow.Models;
using Nullref.HireHub.Services.Core.Features.Workflow.Queries;

namespace Nullref.HireHub.RestApi.Controllers;

/// <summary>
/// Hiring pipelines and their stages. Reads are gated on ViewKanbanBoard because the board
/// cannot render its columns without them; writes are gated on ManagePipelines, which only the
/// Admin role is seeded with.
///
/// The StageTransition/rule/effect configuration actions below (TIER0-CHUNK16-SPEC.md §8) are
/// pure pipeline-config surfaces, so they are gated on ManagePipelines too, per §0 Decision 9 —
/// same permission as every other write on this controller, no new PermissionConstants value.
/// </summary>
[ApiVersion("1")]
[Route($"api/v{{version:apiVersion}}/{ControllerMainPath}")]
[Authorize]
public class PipelineController(IMediator mediator) : ApiControllerBase
{
    internal const string ControllerMainPath = "pipelines";
    internal const string DefaultPath = "default";
    internal const string TemplatesPath = "templates";
    internal const string FromTemplatePath = "from-template";
    internal const string StagesPath = "stages";
    internal const string OrderPath = "order";
    internal const string TransitionsPath = "transitions";
    internal const string WorkflowPath = "workflow";
    internal const string RulesPath = "rules";
    internal const string EffectsPath = "effects";

    [HttpGet]
    [HasPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets the list of pipelines for the tenant")]
    public async Task<ActionResult<ListItemsModel<PipelineModel>>> GetList()
    {
        var query = new ListPipelineQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{DefaultPath}")]
    [HasPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets the tenant's default pipeline")]
    public async Task<ActionResult<PipelineModel>> GetDefault()
    {
        var query = new GetDefaultPipelineQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpGet($"{TemplatesPath}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Gets the starter pipeline templates offered by the setup wizard")]
    public async Task<ActionResult<ListItemsModel<PipelineTemplateModel>>> GetListTemplates()
    {
        var query = new ListTemplatesPipelineQuery();
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost($"{FromTemplatePath}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Creates a pipeline from a starter template, optionally making it the default")]
    public async Task<ActionResult<PipelineModel>> CreateFromTemplate([FromBody, Required] CreatePipelineFromTemplateModel model)
    {
        var command = new CreateFromTemplatePipelineCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpGet($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets a pipeline by id")]
    public async Task<ActionResult<PipelineModel>> Get([FromRoute, Required] Guid id)
    {
        var query = new GetPipelineQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>The pipeline's workflow as MoveStage enforces it: its stages and every allowed move between them
    /// (FromStageId null = from any Active-kind stage). Read-only and gated like the pipeline itself (ViewKanbanBoard), because the
    /// "Explain workflow" graph is a view of the board's pipeline; the transition CRUD below stays behind ManagePipelines. A pipeline
    /// with no persisted transitions answers with the defaults derived from its stages.</summary>
    [HttpGet($"{{{nameof(id)}:guid}}/{WorkflowPath}")]
    [HasPermission(PermissionConstants.ViewKanbanBoard)]
    [SwaggerOperation(Summary = "Gets a pipeline's workflow: its stages and the moves between them that are allowed")]
    public async Task<ActionResult<WorkflowModel>> GetWorkflow([FromRoute, Required] Guid id)
    {
        var query = new GetWorkflowPipelineQuery(id);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    [HttpPost]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Creates a pipeline")]
    public async Task<ActionResult<PipelineModel>> Create([FromBody, Required] CreatePipelineModel model)
    {
        var command = new CreatePipelineCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Updates a pipeline by id")]
    public async Task<ActionResult<PipelineModel>> Update([FromRoute, Required] Guid id, [FromBody, Required] UpdatePipelineModel model)
    {
        var command = new UpdatePipelineCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPost($"{{{nameof(id)}:guid}}/{StagesPath}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Adds a stage to a pipeline by id")]
    public async Task<ActionResult<PipelineStageModel>> ExecuteAddStage([FromRoute, Required] Guid id, [FromBody, Required] CreatePipelineStageModel model)
    {
        var command = new AddStagePipelineCommand(id, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{StagesPath}/{{{nameof(stageId)}:guid}}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Updates a pipeline stage by id")]
    public async Task<ActionResult<PipelineStageModel>> UpdateStage([FromRoute, Required] Guid stageId, [FromBody, Required] UpdatePipelineStageModel model)
    {
        var command = new UpdateStagePipelineCommand(stageId, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{{{nameof(id)}:guid}}/{StagesPath}/{OrderPath}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Reorders the stages of a pipeline by id")]
    public async Task<IActionResult> UpdateNoReturnReorderStages([FromRoute, Required] Guid id, [FromBody, Required] ReorderPipelineStagesModel model)
    {
        var command = new ReorderStagesPipelineCommand(id, model);
        await mediator.Send(command);
        return NoContent();
    }

    [HttpGet($"{{{nameof(pipelineId)}:guid}}/{TransitionsPath}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Gets every StageTransition on a pipeline, rules and effects included")]
    public async Task<ActionResult<ListItemsModel<StageTransitionModel>>> GetListTransitions([FromRoute, Required] Guid pipelineId)
    {
        var query = new ListForPipelineWorkflowQuery(pipelineId);
        var result = await mediator.Send(query);
        return Ok(result);
    }

    /// <summary>CreateStageTransitionModel carries its own PipelineId (WorkflowService.Create's
    /// only overload), so the route's {pipelineId} — the authoritative one — is copied onto the
    /// bound body model before the service call, the same "route wins over body" precedent every
    /// other nested-create action on this controller follows by taking the parent id as a
    /// separate service-method parameter instead.</summary>
    [HttpPost($"{{{nameof(pipelineId)}:guid}}/{TransitionsPath}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Creates a StageTransition on a pipeline")]
    public async Task<ActionResult<StageTransitionModel>> CreateTransition([FromRoute, Required] Guid pipelineId, [FromBody, Required] CreateStageTransitionModel model)
    {
        model.PipelineId = pipelineId;
        var command = new CreateWorkflowCommand(model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{TransitionsPath}/{{{nameof(transitionId)}:guid}}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Updates a StageTransition by id")]
    public async Task<ActionResult<StageTransitionModel>> UpdateTransition([FromRoute, Required] Guid transitionId, [FromBody, Required] UpdateStageTransitionModel model)
    {
        var command = new UpdateWorkflowCommand(transitionId, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{TransitionsPath}/{{{nameof(transitionId)}:guid}}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Deletes a StageTransition by id, cascading its rules and effects")]
    public async Task<IActionResult> DeleteTransition([FromRoute, Required] Guid transitionId)
    {
        var command = new DeleteWorkflowCommand(transitionId);
        await mediator.Send(command);
        return NoContent();
    }

    [HttpPost($"{TransitionsPath}/{{{nameof(transitionId)}:guid}}/{RulesPath}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Adds a rule to a StageTransition")]
    public async Task<ActionResult<TransitionRuleModel>> ExecuteAddRule([FromRoute, Required] Guid transitionId, [FromBody, Required] CreateTransitionRuleModel model)
    {
        var command = new AddRuleWorkflowCommand(transitionId, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{RulesPath}/{{{nameof(ruleId)}:guid}}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Updates a TransitionRule by id")]
    public async Task<ActionResult<TransitionRuleModel>> UpdateRule([FromRoute, Required] Guid ruleId, [FromBody, Required] UpdateTransitionRuleModel model)
    {
        var command = new UpdateRuleWorkflowCommand(ruleId, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{RulesPath}/{{{nameof(ruleId)}:guid}}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Deletes a TransitionRule by id")]
    public async Task<IActionResult> DeleteRule([FromRoute, Required] Guid ruleId)
    {
        var command = new DeleteRuleWorkflowCommand(ruleId);
        await mediator.Send(command);
        return NoContent();
    }

    [HttpPost($"{TransitionsPath}/{{{nameof(transitionId)}:guid}}/{EffectsPath}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Adds an effect to a StageTransition")]
    public async Task<ActionResult<TransitionEffectModel>> ExecuteAddEffect([FromRoute, Required] Guid transitionId, [FromBody, Required] CreateTransitionEffectModel model)
    {
        var command = new AddEffectWorkflowCommand(transitionId, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpPut($"{EffectsPath}/{{{nameof(effectId)}:guid}}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Updates a TransitionEffect by id")]
    public async Task<ActionResult<TransitionEffectModel>> UpdateEffect([FromRoute, Required] Guid effectId, [FromBody, Required] UpdateTransitionEffectModel model)
    {
        var command = new UpdateEffectWorkflowCommand(effectId, model);
        var result = await mediator.Send(command);
        return Ok(result);
    }

    [HttpDelete($"{EffectsPath}/{{{nameof(effectId)}:guid}}")]
    [HasPermission(PermissionConstants.ManagePipelines)]
    [SwaggerOperation(Summary = "Deletes a TransitionEffect by id")]
    public async Task<IActionResult> DeleteEffect([FromRoute, Required] Guid effectId)
    {
        var command = new DeleteEffectWorkflowCommand(effectId);
        await mediator.Send(command);
        return NoContent();
    }
}
