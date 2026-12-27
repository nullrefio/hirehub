namespace Nullref.HireHub.Services.Core.Features.Workflow.Models;

/// <summary>A configured move between two stages of a Pipeline (TIER0-CHUNK16-SPEC.md §4/§7),
/// with its rules and effects included — the shape ListForPipeline/Get return.</summary>
public class StageTransitionModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid PipelineId { get; set; }

    /// <summary>Null means a global transition — matches from any stage in the pipeline.</summary>
    public Guid? FromStageId { get; set; }

    [Required]
    public Guid ToStageId { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public bool IsActive { get; set; }

    public List<TransitionRuleModel> Rules { get; set; } = [];

    public List<TransitionEffectModel> Effects { get; set; } = [];
}

public class CreateStageTransitionModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid PipelineId { get; set; }

    /// <summary>Null means a global transition — matches from any stage in the pipeline.</summary>
    public Guid? FromStageId { get; set; }

    [Required]
    public Guid ToStageId { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public bool IsActive { get; set; } = true;
}

/// <summary>Does not carry PipelineId — a transition's pipeline is fixed at creation, the same
/// "identity fields aren't editable" convention CreatePipelineStageModel/UpdatePipelineStageModel
/// already follow for PipelineId.</summary>
public class UpdateStageTransitionModel : AbstractValidatableModel, IModel
{
    public Guid? FromStageId { get; set; }

    [Required]
    public Guid ToStageId { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public bool IsActive { get; set; } = true;
}
