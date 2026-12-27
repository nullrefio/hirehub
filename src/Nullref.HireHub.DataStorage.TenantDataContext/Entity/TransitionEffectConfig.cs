namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// The persisted shape of TransitionEffect.Config — a plain, self-contained POCO with no
/// validation, declared directly in this project per CONVENTIONS.md Amendment A11. Field-for-field
/// the same shape as Services.Core's wire-facing TransitionEffectConfigModel (Infrastructure), but
/// this type is never sent across the wire — WorkflowService converts between the two at the
/// entity/model boundary (see Workflow's ToModel()/ToEntity() extensions).
///
/// [ModelIgnore]: same reasoning as FilterNode's own doc comment.
/// </summary>
[ModelIgnore]
public class TransitionEffectConfig
{
    public Guid? EmailTemplateId { get; set; }

    public Guid? CustomFieldId { get; set; }

    public string? Value { get; set; }
}
