namespace Nullref.HireHub.Services.Core.Features.Pipeline.Models;

/// <summary>A pipeline's resolved workflow, as GET /pipelines/{id}/workflow returns it: its stages and every move between them
/// that MoveStage allows. Response-only.</summary>
public class WorkflowModel : IModel
{
    [Required]
    public Guid PipelineId { get; set; }
    [Required]
    public string PipelineName { get; set; } = string.Empty;
    public List<PipelineStageModel> Stages { get; set; } = [];
    public List<PipelineTransitionModel> Transitions { get; set; } = [];
}

/// <summary>One allowed move. <see cref="FromStageId"/> null means "from any Active-kind stage" (JIRA's "Any status" transition).
/// For a pipeline that has no persisted transitions yet the set is derived on the fly (PipelineTransitionDefaults) and the Ids are
/// stable synthetic ones: fine as list keys, but they match no transition row.</summary>
public class PipelineTransitionModel : IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    public Guid? FromStageId { get; set; }
    [Required]
    public Guid ToStageId { get; set; }
}
