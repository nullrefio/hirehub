namespace Nullref.HireHub.Services.Core.Features.Workflow.Models;

/// <summary>ITransitionRuleEvaluationService.EvaluateAll/EvaluateConditions' result
/// (TIER0-CHUNK16-SPEC.md §7) — a plain internal DTO, not an IModel: it is never bound as
/// request input and is not itself returned across the REST boundary this chunk (MoveStage
/// consumes it to decide whether to throw; GetAvailableTransitions folds it into
/// AvailableTransitionModel, which is the IModel that actually crosses the wire).</summary>
public class RuleEvaluationResultModel
{
    public bool Passed { get; set; } = true;

    public List<string> FailureMessages { get; set; } = [];
}
