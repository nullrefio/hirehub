namespace Nullref.HireHub.Services.Core.Features.Pipeline.Models;

public class PipelineModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    [Required]
    public bool IsDefault { get; set; }
    [Required]
    public bool IsActive { get; set; }
    public List<PipelineStageModel> Stages { get; set; } = [];
}

public class PipelineStageModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid PipelineId { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    public string? CandidateFacingName { get; set; }
    [Required]
    public int Ordinal { get; set; }
    [Required]
    public StageKindConstants Kind { get; set; }
    [Required]
    public StageMilestoneConstants Milestone { get; set; }
    [Required]
    public bool IsSelectionProcedure { get; set; }
    public int? TargetDays { get; set; }

    /// <summary>Soft lower limit on the tickets in this column (Chunk 52c); null means none.</summary>
    public int? MinTickets { get; set; }

    /// <summary>Soft upper limit on the tickets in this column (Chunk 52c); null means none.</summary>
    public int? MaxTickets { get; set; }
}

/// <summary>The one rule for a stage's ticket limits (Chunk 52c): each is at least 0, and Min is at most Max when both are set.</summary>
internal static class StageLimitRules
{
    public static IEnumerable<ValidationResult> Validate(int? minTickets, int? maxTickets)
    {
        if (minTickets < 0)
            yield return new ValidationResult("MinTickets must be 0 or more.", [nameof(PipelineStageModel.MinTickets)]);
        if (maxTickets < 0)
            yield return new ValidationResult("MaxTickets must be 0 or more.", [nameof(PipelineStageModel.MaxTickets)]);
        if (minTickets >= 0 && maxTickets >= 0 && minTickets > maxTickets)
            yield return new ValidationResult("MinTickets cannot be more than MaxTickets.", [nameof(PipelineStageModel.MinTickets)]);
    }
}

public class CreatePipelineModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public class UpdatePipelineModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    [Required]
    public bool IsActive { get; set; } = true;
}

public class CreatePipelineStageModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    public string? CandidateFacingName { get; set; }
    [Required]
    public StageKindConstants Kind { get; set; } = StageKindConstants.Active;
    [Required]
    public StageMilestoneConstants Milestone { get; set; }
    [Required]
    public bool IsSelectionProcedure { get; set; }
    public int? TargetDays { get; set; }
    public int? MinTickets { get; set; }
    public int? MaxTickets { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;
        foreach (var result in StageLimitRules.Validate(MinTickets, MaxTickets))
            yield return result;
    }
}

public class UpdatePipelineStageModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    public string? CandidateFacingName { get; set; }
    [Required]
    public StageKindConstants Kind { get; set; }
    [Required]
    public StageMilestoneConstants Milestone { get; set; }
    [Required]
    public bool IsSelectionProcedure { get; set; }
    public int? TargetDays { get; set; }
    public int? MinTickets { get; set; }
    public int? MaxTickets { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;
        foreach (var result in StageLimitRules.Validate(MinTickets, MaxTickets))
            yield return result;
    }
}

public class ReorderPipelineStagesModel : AbstractValidatableModel, IModel
{
    /// <summary>Every stage id in the pipeline, in the order they should appear.</summary>
    public List<Guid> OrderedStageIds { get; set; } = [];
}
