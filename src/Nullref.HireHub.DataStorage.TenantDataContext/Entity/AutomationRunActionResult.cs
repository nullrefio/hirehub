using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One AutomationAction's outcome within an AutomationRun (TIER0-CHUNK17-SPEC.md §4/§0
/// Decision 8) — mirrors Services.Core's Workflow-feature EffectExecutionResultModel
/// field-for-field, a plain, self-contained POCO with no validation, declared directly in this
/// project per CONVENTIONS.md Amendment A11. Stored as a jsonb list on AutomationRun.ActionResults
/// rather than a separate table, since a run's action results have no independent existence
/// outside their parent run.
///
/// [ModelIgnore]: same reasoning as FilterNode's own doc comment.
/// </summary>
[ModelIgnore]
public class AutomationRunActionResult
{
    public AutomationActionKindConstants ActionKind { get; set; }

    public bool Succeeded { get; set; }

    public string? Error { get; set; }
}
