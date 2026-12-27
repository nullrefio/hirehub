namespace Nullref.HireHub.Services.Core.Features.Pipeline.Models;

/// <summary>A starter pipeline offered by the first-run setup wizard (NEW-FEATURES-PLAN.md Chunk 48). Static data, not
/// a database row: <see cref="Key"/> is the stable id the client sends back to <c>POST pipelines/from-template</c>.</summary>
public class PipelineTemplateModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Key { get; set; } = string.Empty;
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public string Description { get; set; } = string.Empty;

    /// <summary>"medical" for the starter-wizard pipelines, "general" for the original four. The starter wizard lists only the
    /// medical ones.</summary>
    [Required]
    public string Sector { get; set; } = "general";

    /// <summary>Whether the starter wizard ticks this template by default.</summary>
    [Required]
    public bool Preselected { get; set; }
    public List<PipelineTemplateStageModel> Stages { get; set; } = [];
}

public class PipelineTemplateStageModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public StageKindConstants Kind { get; set; }
    [Required]
    public StageMilestoneConstants Milestone { get; set; }
    [Required]
    public bool IsSelectionProcedure { get; set; }

    /// <summary>Target days in the stage (drives SLA alerts); null for stages without a target.</summary>
    public int? TargetDays { get; set; }
}

public class CreatePipelineFromTemplateModel : AbstractValidatableModel, IModel
{
    [Required]
    public string TemplateKey { get; set; } = string.Empty;

    /// <summary>The new pipeline's name; blank means the template's own name.</summary>
    public string? Name { get; set; }

    /// <summary>Make the new pipeline the tenant's default (the one a job gets when none is chosen).</summary>
    [Required]
    public bool MakeDefault { get; set; }
}
