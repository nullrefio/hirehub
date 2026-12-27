namespace Nullref.HireHub.Services.Core.Features.Automation.Models;

/// <summary>One ordered action an AutomationRule runs once its trigger fires and its optional
/// Condition passes (TIER0-CHUNK17-SPEC.md §4/§6). Config is left unannotated (no [Required])
/// per CONVENTIONS.md A9 — see AutomationRuleModel's own note on TransitionRuleModel's identical
/// precedent.</summary>
public class AutomationActionModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public Guid AutomationRuleId { get; set; }

    [Required]
    public AutomationActionKindConstants ActionKind { get; set; }

    public AutomationActionConfigModel Config { get; set; } = new();

    [Required]
    public int Ordinal { get; set; }
}

public class CreateAutomationActionModel : AbstractValidatableModel, IModel
{
    [Required]
    public AutomationActionKindConstants ActionKind { get; set; }

    public AutomationActionConfigModel Config { get; set; } = new();

    [Required]
    public int Ordinal { get; set; }
}

public class UpdateAutomationActionModel : AbstractValidatableModel, IModel
{
    [Required]
    public AutomationActionKindConstants ActionKind { get; set; }

    public AutomationActionConfigModel Config { get; set; } = new();

    [Required]
    public int Ordinal { get; set; }
}
