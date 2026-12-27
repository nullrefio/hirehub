namespace Nullref.HireHub.Services.Core.Features.Workflow.Models;

/// <summary>One best-effort action a StageTransition runs after the move commits
/// (TIER0-CHUNK16-SPEC.md §4/§6). Config is left unannotated (no [Required]) per CONVENTIONS.md
/// A9 — see TransitionRuleModel's own note.</summary>
public class TransitionEffectModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid StageTransitionId { get; set; }
    [Required]
    public EffectKindConstants EffectKind { get; set; }
    public TransitionEffectConfigModel Config { get; set; } = new();
    [Required]
    public int Ordinal { get; set; }
}

public class CreateTransitionEffectModel : AbstractValidatableModel, IModel
{
    [Required]
    public EffectKindConstants EffectKind { get; set; }
    public TransitionEffectConfigModel Config { get; set; } = new();
    [Required]
    public int Ordinal { get; set; }
}

public class UpdateTransitionEffectModel : AbstractValidatableModel, IModel
{
    [Required]
    public EffectKindConstants EffectKind { get; set; }
    public TransitionEffectConfigModel Config { get; set; } = new();
    [Required]
    public int Ordinal { get; set; }
}
