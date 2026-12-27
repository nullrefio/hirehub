using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// The persisted shape of TransitionRule.Config — a plain, self-contained POCO with no
/// validation, declared directly in this project per CONVENTIONS.md Amendment A11. Field-for-field
/// the same shape as Services.Core's wire-facing TransitionRuleConfigModel (Infrastructure), but
/// this type is never sent across the wire — WorkflowService converts between the two at the
/// entity/model boundary (see Workflow's ToModel()/ToEntity() extensions).
///
/// [ModelIgnore]: same reasoning as FilterNode's own doc comment.
/// </summary>
[ModelIgnore]
public class TransitionRuleConfig
{
    public JobRoleConstants? JobRole { get; set; }

    public Guid? StageId { get; set; }

    public Guid? CustomFieldId { get; set; }

    public FilterOperatorConstants? Operator { get; set; }

    public string? Value { get; set; }

    public int? MinCount { get; set; }

    public int? Days { get; set; }

    public NotSameActorAsSourceConstants? CompareTo { get; set; }
}
