using Nullref.HireHub.Services.Core.Features.Automation.Models;
using Nullref.HireHub.Services.Core.Features.SavedView.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Automation.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the Automation feature's services.
/// Config/Condition mapping runs entirely in memory (LINQ-to-Objects), never inside an
/// IQueryable projection: CONVENTIONS.md A11 means the entity- and model-shaped Config/Condition
/// types differ, and EF cannot translate a ToModel()/ToEntity() call into SQL — the same
/// reasoning the Workflow feature's own Extensions.cs documents. Callers materialize entities
/// first (see AutomationService.Project), then call these.</summary>
public static class Extensions
{
    public static AutomationRuleModel ToModel(this TenantDataContext.Entity.AutomationRule entity) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        JobId = entity.JobId,
        TriggerKind = entity.TriggerKind,
        TriggerStageId = entity.TriggerStageId,
        TriggerDays = entity.TriggerDays,
        Condition = entity.Condition?.ToModel(),
        IsActive = entity.IsActive,
        Actions = entity.Actions.OrderBy(x => x.Ordinal).Select(x => x.ToModel()).ToList(),
    };

    public static AutomationActionModel ToModel(this TenantDataContext.Entity.AutomationAction entity) => new()
    {
        Id = entity.Id,
        AutomationRuleId = entity.AutomationRuleId,
        ActionKind = entity.ActionKind,
        Config = entity.Config.ToModel(),
        Ordinal = entity.Ordinal,
    };

    public static AutomationRunModel ToModel(this TenantDataContext.Entity.AutomationRun entity) => new()
    {
        Id = entity.Id,
        AutomationRuleId = entity.AutomationRuleId,
        TicketId = entity.TicketId,
        CandidateId = entity.CandidateId,
        TriggerKind = entity.TriggerKind,
        TriggeredAt = entity.TriggeredAt,
        ConditionPassed = entity.ConditionPassed,
        ActionResults = entity.ActionResults.Select(x => x.ToModel()).ToList(),
        Error = entity.Error,
    };

    public static AutomationRunActionResultModel ToModel(this TenantDataContext.Entity.AutomationRunActionResult result) => new()
    {
        ActionKind = result.ActionKind,
        Succeeded = result.Succeeded,
        Error = result.Error,
    };

    public static AutomationActionConfigModel ToModel(this TenantDataContext.Entity.AutomationActionConfig config) => new()
    {
        EmailTemplateId = config.EmailTemplateId,
        CustomFieldId = config.CustomFieldId,
        Value = config.Value,
        TargetStageId = config.TargetStageId,
        ChatChannelId = config.ChatChannelId,
    };

    public static TenantDataContext.Entity.AutomationActionConfig ToEntity(this AutomationActionConfigModel model) => new()
    {
        EmailTemplateId = model.EmailTemplateId,
        CustomFieldId = model.CustomFieldId,
        Value = model.Value,
        TargetStageId = model.TargetStageId,
        ChatChannelId = model.ChatChannelId,
    };
}
