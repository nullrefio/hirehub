namespace Nullref.HireHub.Services.Core.Features.Job.Models;

/// <summary>A sample job the first-run setup wizard offers as a starting point (NEW-FEATURES-PLAN.md Chunk 48). Static
/// data. The pay range is deliberately absent: it is left blank for the user to fill in.</summary>
public class JobTemplateModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Key { get; set; } = string.Empty;

    /// <summary>The key of the pipeline template (industry) this sample belongs to, so the wizard can show the samples
    /// that match the process the user picked.</summary>
    [Required]
    public string PipelineTemplateKey { get; set; } = string.Empty;

    [Required]
    public string Title { get; set; } = string.Empty;
    [Required]
    public string Summary { get; set; } = string.Empty;

    /// <summary>Plain text, like Job.Description.</summary>
    [Required]
    public string Description { get; set; } = string.Empty;

    [Required]
    public string EmploymentType { get; set; } = string.Empty;
}
