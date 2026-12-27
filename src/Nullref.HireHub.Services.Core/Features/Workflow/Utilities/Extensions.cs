using Nullref.HireHub.Services.Core.Features.Workflow.Models;

namespace Nullref.HireHub.Services.Core.Features.Workflow.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the Workflow feature's services.
/// Config/StageTransition mapping runs entirely in memory (LINQ-to-Objects), never inside an
/// IQueryable projection: CONVENTIONS.md A11 means the entity- and model-shaped Config types
/// differ, and EF cannot translate a ToModel()/ToEntity() call into SQL. Callers materialize
/// entities first (see WorkflowService.Project), then call these.</summary>
public static class Extensions
{
    public static StageTransitionModel ToModel(this TenantDataContext.Entity.StageTransition entity) => new()
    {
        Id = entity.Id,
        PipelineId = entity.PipelineId,
        FromStageId = entity.FromStageId,
        ToStageId = entity.ToStageId,
        Name = entity.Name,
        IsActive = entity.IsActive,
        Rules = entity.Rules.OrderBy(x => x.Ordinal).Select(x => x.ToModel()).ToList(),
        Effects = entity.Effects.OrderBy(x => x.Ordinal).Select(x => x.ToModel()).ToList(),
    };

    public static TransitionRuleModel ToModel(this TenantDataContext.Entity.TransitionRule entity) => new()
    {
        Id = entity.Id,
        StageTransitionId = entity.StageTransitionId,
        RuleKind = entity.RuleKind,
        Phase = entity.Phase,
        Config = entity.Config.ToModel(),
        Ordinal = entity.Ordinal,
        ErrorMessage = entity.ErrorMessage,
    };

    public static TransitionEffectModel ToModel(this TenantDataContext.Entity.TransitionEffect entity) => new()
    {
        Id = entity.Id,
        StageTransitionId = entity.StageTransitionId,
        EffectKind = entity.EffectKind,
        Config = entity.Config.ToModel(),
        Ordinal = entity.Ordinal,
    };

    public static TransitionRuleConfigModel ToModel(this TenantDataContext.Entity.TransitionRuleConfig config) => new()
    {
        JobRole = config.JobRole,
        StageId = config.StageId,
        CustomFieldId = config.CustomFieldId,
        Operator = config.Operator,
        Value = config.Value,
        MinCount = config.MinCount,
        Days = config.Days,
        CompareTo = config.CompareTo,
    };

    public static TenantDataContext.Entity.TransitionRuleConfig ToEntity(this TransitionRuleConfigModel model) => new()
    {
        JobRole = model.JobRole,
        StageId = model.StageId,
        CustomFieldId = model.CustomFieldId,
        Operator = model.Operator,
        Value = model.Value,
        MinCount = model.MinCount,
        Days = model.Days,
        CompareTo = model.CompareTo,
    };

    public static TransitionEffectConfigModel ToModel(this TenantDataContext.Entity.TransitionEffectConfig config) => new()
    {
        EmailTemplateId = config.EmailTemplateId,
        CustomFieldId = config.CustomFieldId,
        Value = config.Value,
    };

    public static TenantDataContext.Entity.TransitionEffectConfig ToEntity(this TransitionEffectConfigModel model) => new()
    {
        EmailTemplateId = model.EmailTemplateId,
        CustomFieldId = model.CustomFieldId,
        Value = model.Value,
    };
}
