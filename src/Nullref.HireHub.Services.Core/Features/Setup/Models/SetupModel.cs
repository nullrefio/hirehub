namespace Nullref.HireHub.Services.Core.Features.Setup.Models;

/// <summary>How far the tenant has got through the first-run setup (NEW-FEATURES-PLAN.md Chunk 48). Every flag is
/// computed from existing data on each call; nothing about the wizard is stored, so it resumes wherever the data says.</summary>
public class SetupStatusModel : AbstractValidatableModel, IModel
{
    /// <summary>The company has a logo or a headline.</summary>
    [Required]
    public bool CompanyProfileDone { get; set; }

    /// <summary>The tenant has a pipeline other than the seeded default, or has changed the seeded default.</summary>
    [Required]
    public bool PipelineReady { get; set; }

    [Required]
    public bool FirstJobCreated { get; set; }

    /// <summary>At least one job is posted to the career site.</summary>
    [Required]
    public bool FirstJobPosted { get; set; }

    /// <summary>More than one active user.</summary>
    [Required]
    public bool TeammateAdded { get; set; }

    /// <summary>The tenant's career site, or null when the deployment has no <c>PublicSiteBaseUrl</c>.</summary>
    public string? CareerSiteUrl { get; set; }
}
