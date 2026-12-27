namespace Nullref.HireHub.Services.Core.Features.Workflow.Models;

/// <summary>One predicate a StageTransition must satisfy before MoveStage allows the move
/// (TIER0-CHUNK16-SPEC.md §4/§5). Config is left unannotated (no [Required]) per CONVENTIONS.md
/// A9 — A9 only requires [Required] on non-nullable string/value-type properties, not on
/// reference-type properties such as this nested config model.</summary>
public class TransitionRuleModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid StageTransitionId { get; set; }
    [Required]
    public RuleKindConstants RuleKind { get; set; }
    [Required]
    public RulePhaseConstants Phase { get; set; }
    public TransitionRuleConfigModel Config { get; set; } = new();
    [Required]
    public int Ordinal { get; set; }

    /// <summary>Overrides the rule kind's default failure message when set.</summary>
    public string? ErrorMessage { get; set; }
}

public class CreateTransitionRuleModel : AbstractValidatableModel, IModel
{
    [Required]
    public RuleKindConstants RuleKind { get; set; }
    [Required]
    public RulePhaseConstants Phase { get; set; }
    public TransitionRuleConfigModel Config { get; set; } = new();
    [Required]
    public int Ordinal { get; set; }
    public string? ErrorMessage { get; set; }
}

public class UpdateTransitionRuleModel : AbstractValidatableModel, IModel
{
    [Required]
    public RuleKindConstants RuleKind { get; set; }
    [Required]
    public RulePhaseConstants Phase { get; set; }
    public TransitionRuleConfigModel Config { get; set; } = new();
    [Required]
    public int Ordinal { get; set; }
    public string? ErrorMessage { get; set; }
}
