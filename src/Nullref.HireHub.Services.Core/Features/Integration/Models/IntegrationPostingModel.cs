namespace Nullref.HireHub.Services.Core.Features.Integration.Models;

/// <summary>
/// A job HireHub publishes, as an integration client that has postings enabled sees it (INTEGRATION-API-SPEC.md 6.3).
/// Everything except <see cref="Id"/>, <see cref="IsAvailable"/> and <see cref="OwnedByYou"/> is optional because a
/// "tombstone" (<c>isAvailable: false</c>, in the feed when <c>updatedSince</c> is given) carries only the id (and the
/// <c>updatedAt</c> the feed cursor needs, plus <c>ownedByYou</c>/<c>externalId</c> when the client owns it): that is how a
/// board learns to take a listing down. Confidential jobs never appear, not even as tombstones.
/// </summary>
public class IntegrationPostingModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("HireHub's id for the posting.")]
    public Guid Id { get; set; }
    /// <summary>False = take the listing down (only <see cref="Id"/> and <see cref="UpdatedAt"/> are meaningful).</summary>
    [Required]
    [System.ComponentModel.Description("False = take this listing down; everything but id, updatedAt (and your externalId if it is your job) is empty.")]
    public bool IsAvailable { get; set; }
    [System.ComponentModel.Description("The job title.")]
    public string? Title { get; set; }
    [System.ComponentModel.Description("A short teaser.")]
    public string? Summary { get; set; }
    /// <summary>Only on the single-posting endpoint.</summary>
    [System.ComponentModel.Description("Only on GET /postings/{id}.")]
    public string? Description { get; set; }
    [System.ComponentModel.Description("Where the job is.")]
    public string? Location { get; set; }
    [System.ComponentModel.Description("Free text.")]
    public string? Specialty { get; set; }
    [System.ComponentModel.Description("Where the work is done.")]
    public string? Facility { get; set; }
    [System.ComponentModel.Description("For example Travel or Permanent.")]
    public string? EmploymentType { get; set; }
    [System.ComponentModel.Description("Date, no time.")]
    public DateOnly? StartDate { get; set; }
    [System.ComponentModel.Description("0 means permanent.")]
    public int? DurationWeeks { get; set; }
    [System.ComponentModel.Description("For example Nights, 3x12.")]
    public string? Shift { get; set; }
    [System.ComponentModel.Description("The pay range, when the company publishes one.")]
    public IntegrationCompensationModel? Compensation { get; set; }
    [System.ComponentModel.Description("When the job was posted (UTC).")]
    public DateTime? PostedAt { get; set; }
    [System.ComponentModel.Description("UTC. The change feed is ordered by this.")]
    public DateTime? UpdatedAt { get; set; }
    [System.ComponentModel.Description("The posting on the HireHub career site.")]
    public string? CareerSiteUrl { get; set; }
    /// <summary>Set when the job is applied for on its owner's own site instead of HireHub (a client-owned job
    /// posted to the career site). Applications for such a job are refused with 409 <c>apply_on_source_site</c>.</summary>
    [System.ComponentModel.Description("Only for postings your client owns.")]
    public string? ExternalUrl { get; set; }
    /// <summary>True when there is at least one (non-confidential) screener question.</summary>
    [System.ComponentModel.Description("Whether GET /postings/{id}/questions has anything to collect.")]
    public bool? HasQuestions { get; set; }
    /// <summary>True when the calling client owns the posting; then <see cref="ExternalId"/> is its own id for it.</summary>
    [Required]
    [System.ComponentModel.Description("True when the job is one your client pushed; only then is externalId filled.")]
    public bool OwnedByYou { get; set; }
    [System.ComponentModel.Description("Your id for the job; only on postings your client owns.")]
    public string? ExternalId { get; set; }
}

public class ListIntegrationPostingsModel : IntegrationFeedQueryModel, IModel
{
}

/// <summary>One screener question of a posting. <see cref="Id"/> is the key of the <c>answers</c> object of an
/// application (the tenant-wide custom field id).</summary>
public class IntegrationQuestionModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("Use it as the key of an application's answers.")]
    public Guid Id { get; set; }
    [Required]
    [System.ComponentModel.Description("The question text to show the candidate.")]
    public string Label { get; set; } = string.Empty;
    /// <summary>Text, Multiline, Date, DateTime or Numeric.</summary>
    [Required]
    [System.ComponentModel.Description("Text, Multiline, Date, DateTime or Numeric.")]
    public CustomFieldTypeConstants Type { get; set; }
    [Required]
    [System.ComponentModel.Description("Required questions must be answered when applying.")]
    public bool IsRequired { get; set; }
    [System.ComponentModel.Description("Placeholder hint text.")]
    public string? GhostText { get; set; }
    [Required]
    [System.ComponentModel.Description("Ascending order to show the questions in.")]
    public int DisplayOrder { get; set; }
}

/// <summary>The tenant's public career-site profile (INTEGRATION-API-SPEC.md 6.1), for "Posted by ..." branding.</summary>
public class IntegrationCompanyModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("The company name.")]
    public string Name { get; set; } = string.Empty;
    [System.ComponentModel.Description("The company website.")]
    public string? Website { get; set; }
    [System.ComponentModel.Description("A public URL of the logo image.")]
    public string? LogoUrl { get; set; }
    [System.ComponentModel.Description("The brand colour, e.g. #1d4ed8.")]
    public string? PrimaryColorHex { get; set; }
    [System.ComponentModel.Description("The career site headline.")]
    public string? Headline { get; set; }
    /// <summary>The tenant's career site; null when the deployment has no <c>PublicSiteBaseUrl</c> or the tenant has no slug.</summary>
    [System.ComponentModel.Description("The company's HireHub career site; null when the deployment has none.")]
    public string? CareerSiteUrl { get; set; }
}
