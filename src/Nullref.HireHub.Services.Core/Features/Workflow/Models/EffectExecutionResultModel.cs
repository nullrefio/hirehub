namespace Nullref.HireHub.Services.Core.Features.Workflow.Models;

/// <summary>ITransitionEffectExecutionService.Execute's per-effect result
/// (TIER0-CHUNK16-SPEC.md §0 Decision 10/§7) — a plain internal DTO, same reasoning
/// RuleEvaluationResultModel documents. Best-effort: a failed effect is reported here, not
/// thrown, so the caller can optionally log/surface it without Execute itself ever throwing.</summary>
public class EffectExecutionResultModel : AbstractValidatableModel, IModel
{
    public EffectKindConstants EffectKind { get; set; }

    public bool Succeeded { get; set; }

    public string? Error { get; set; }
}
