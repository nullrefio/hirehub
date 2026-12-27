using System.Diagnostics.CodeAnalysis;

namespace Nullref.HireHub.Services.Core.Features.Automation.Models;

/// <summary>A tenant-configured "when X happens, do Y" policy (TIER0-CHUNK17-SPEC.md §4/§7),
/// with its ordered Actions included — the shape List/Get return. Condition is left unannotated
/// (no [Required]) per CONVENTIONS.md A9 — A9 only requires [Required] on non-nullable
/// string/value-type properties, and null here is itself a real, valid state (unconditional —
/// every matching-trigger ticket fires).</summary>
public class AutomationRuleModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>Null means tenant-wide — applies across every job/pipeline (§0 Decision 11).</summary>
    public Guid? JobId { get; set; }

    [Required]
    public AutomationTriggerKindConstants TriggerKind { get; set; }

    /// <summary>TicketEnteredStage only: null = "any stage". Ignored by every other trigger kind.</summary>
    public Guid? TriggerStageId { get; set; }

    /// <summary>DaysInStageAtLeast (days in the stage) and AssignmentEndingInDays (days left on the assignment, 1 to 90, Chunk 54c). Ignored by every other trigger kind.</summary>
    public int? TriggerDays { get; set; }

    /// <summary>Null = unconditional — every matching-trigger ticket fires.</summary>
    public FilterNodeModel? Condition { get; set; }

    [Required]
    public bool IsActive { get; set; }

    public List<AutomationActionModel> Actions { get; set; } = [];
}

public class CreateAutomationRuleModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;

    public Guid? JobId { get; set; }

    [Required]
    public AutomationTriggerKindConstants TriggerKind { get; set; }

    public Guid? TriggerStageId { get; set; }

    public int? TriggerDays { get; set; }

    public FilterNodeModel? Condition { get; set; }

    [Required]
    public bool IsActive { get; set; } = true;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        => AutomationTriggerRules.Validate(base.Validate(validationContext), TriggerKind, TriggerDays);
}

/// <summary>Same field shape as CreateAutomationRuleModel — unlike CreateStageTransitionModel/
/// UpdateStageTransitionModel (TIER0-CHUNK16-SPEC.md §7), an AutomationRule has no identity
/// field fixed at creation the way a StageTransition's PipelineId is: JobId is a mutable scope
/// filter, not the config object's parent, so every field here stays editable.</summary>
public class UpdateAutomationRuleModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;

    public Guid? JobId { get; set; }

    [Required]
    public AutomationTriggerKindConstants TriggerKind { get; set; }

    public Guid? TriggerStageId { get; set; }

    public int? TriggerDays { get; set; }

    public FilterNodeModel? Condition { get; set; }

    [Required]
    public bool IsActive { get; set; } = true;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        => AutomationTriggerRules.Validate(base.Validate(validationContext), TriggerKind, TriggerDays);
}

/// <summary>The one trigger-specific check the rule models make (Chunk 54c): an AssignmentEndingInDays rule needs a look-ahead of 1 to 90 days (a rule with none would silently never fire). The other kinds are unchanged.</summary>
internal static class AutomationTriggerRules
{
    public static IEnumerable<ValidationResult> Validate(IEnumerable<ValidationResult> inherited, AutomationTriggerKindConstants kind, int? triggerDays)
    {
        foreach (var result in inherited)
            yield return result;

        if (kind == AutomationTriggerKindConstants.AssignmentEndingInDays && triggerDays is not (>= 1 and <= 90))
            yield return new ValidationResult("An assignment-ending rule needs a number of days between 1 and 90.", [nameof(CreateAutomationRuleModel.TriggerDays)]);
    }
}

/// <summary>Query params for IAutomationService.List (CONVENTIONS.md A10). All optional;
/// PageNumber/PageSize follow PagingCriteriaModel's own defaults.</summary>
public class AutomationRuleQueryModel : PagingCriteriaModel, IValidatableObject
{
    public Guid? JobId { get; set; }

    public AutomationTriggerKindConstants? TriggerKind { get; set; }

    public bool? IsActive { get; set; }

    [ExcludeFromCodeCoverage]
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => [];
}
