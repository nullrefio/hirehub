namespace Nullref.HireHub.Services.Core.Features.PublicCareerSite.Models;

/// <summary>
/// Hand-written subsets of JobModel/CompanyModel for the anonymous career site
/// (TIER0-CHUNK6-SPEC.md §0 Decision 11) — never reuse the internal models directly. JobModel
/// carries RecruiterUserId/IsConfidential/PipelineId and similar fields that must never reach an
/// anonymous caller; keeping these separate is what makes that a compile-time guarantee rather
/// than a per-field "don't forget to strip this" discipline.
/// </summary>
public class PublicJobModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Title { get; set; } = string.Empty;
    public string? Location { get; set; }
    public DateTime? PostedAt { get; set; }

    /// <summary>Job-board fields copied across from a child board, shown on the job card.
    /// ExternalId is deliberately not here - it is the foreign system's key, not the visitor's.</summary>
    public string? Specialty { get; set; }
    public string? Facility { get; set; }
    public string? Summary { get; set; }
    public string? EmploymentType { get; set; }
    public DateTime? StartDate { get; set; }
    public int? DurationWeeks { get; set; }
    public string? Shift { get; set; }

    /// <summary>Chunk 46c (owner decision 2026-09-29): set only for a job an integration client owns and posted
    /// to the career site. The career site then shows "Apply on {ExternalSourceLabel}" linking to
    /// <see cref="ExternalUrl"/> instead of its own apply form, and the public apply endpoints refuse the job with
    /// 409 <c>apply_on_source_site</c>. Both null on a HireHub-native job. The source label is the client's
    /// public-facing SourceLabel, never its slug or id.</summary>
    public string? ExternalUrl { get; set; }
    public string? ExternalSourceLabel { get; set; }

    /// <summary>Job.CompensationMin/Max/Currency/Period, surfaced whenever fully set on the
    /// underlying Job (TIER0-CHUNK23-SPEC.md §0 Decision 10) — never partially, since the
    /// service-layer model validation (CreateJobModel/UpdateJobModel.Validate) guarantees the
    /// database never holds a partial range to project through in the first place. Shown to every
    /// anonymous visitor once a job is posted — the entire point of this chunk's own feature.</summary>
    public decimal? CompensationMin { get; set; }
    public decimal? CompensationMax { get; set; }
    public string? CompensationCurrency { get; set; }
    public CompensationPeriodConstants? CompensationPeriod { get; set; }
}

/// <summary>The job-detail page's shape — everything PublicJobModel has, plus Description.
/// Kept as its own type (not PublicJobModel + a nullable Description) so the list endpoint's
/// response shape can never accidentally include a full job description.</summary>
public class PublicJobDetailModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Title { get; set; } = string.Empty;
    public string? Location { get; set; }
    public string? Description { get; set; }
    public DateTime? PostedAt { get; set; }

    /// <summary>Same fields as PublicJobModel's own copy.</summary>
    public string? Specialty { get; set; }
    public string? Facility { get; set; }
    public string? Summary { get; set; }
    public string? EmploymentType { get; set; }
    public DateTime? StartDate { get; set; }
    public int? DurationWeeks { get; set; }
    public string? Shift { get; set; }

    /// <summary>Same fields/semantics as PublicJobModel's own copy.</summary>
    public string? ExternalUrl { get; set; }
    public string? ExternalSourceLabel { get; set; }

    /// <summary>Same field/semantics as PublicJobModel's own copy — see its doc comment.
    /// Duplicated rather than shared because PublicJobModel/PublicJobDetailModel are deliberately
    /// separate types (see this file's own class-level doc comment).</summary>
    public decimal? CompensationMin { get; set; }
    public decimal? CompensationMax { get; set; }
    public string? CompensationCurrency { get; set; }
    public CompensationPeriodConstants? CompensationPeriod { get; set; }
}

public class PublicCompanyModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    public string? Website { get; set; }
    public string? LogoUrl { get; set; }
    public string? PrimaryColorHex { get; set; }
    public string? Headline { get; set; }
    public string? CareerSiteDescription { get; set; }
}
