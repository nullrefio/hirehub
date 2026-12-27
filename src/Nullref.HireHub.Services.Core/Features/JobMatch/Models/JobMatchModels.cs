namespace Nullref.HireHub.Services.Core.Features.JobMatch.Models;

/// <summary>One open, posted job of the agency that fits what the candidate said about their availability and preferences (<c>GET candidate/job-matches</c>).</summary>
public class JobMatchModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string Title { get; set; } = string.Empty;

    public string? Facility { get; set; }

    public string? Location { get; set; }

    public string? Specialty { get; set; }

    public string? Shift { get; set; }

    public string? EmploymentType { get; set; }

    public string? Summary { get; set; }

    public DateTime? StartDate { get; set; }

    public int? DurationWeeks { get; set; }

    public decimal? CompensationMin { get; set; }

    public decimal? CompensationMax { get; set; }

    public string? CompensationCurrency { get; set; }

    public CompensationPeriodConstants? CompensationPeriod { get; set; }

    public DateTime? PostedAt { get; set; }

    /// <summary>Why this job is on the list, in plain words ("Your specialty: ICU", "Fits your dates"). Empty when nothing in the candidate's answers narrowed it down.</summary>
    [Required]
    public List<string> MatchReasons { get; set; } = [];

    /// <summary>Higher is a better fit; the list is ordered by it.</summary>
    [Required]
    public int Score { get; set; }

    /// <summary>True when the candidate already has a live application for the job ("I'm interested" was tapped, or they applied another way).</summary>
    [Required]
    public bool AlreadyInterested { get; set; }

    /// <summary>The live application (ticket) when <see cref="AlreadyInterested"/>.</summary>
    public Guid? ApplicationId { get; set; }
}

/// <summary>A page of matches, best first, 25 per page. <see cref="HasAvailability"/> is false for a candidate who never filled in their availability: the list is then empty and the app asks them to set it up.</summary>
public class JobMatchPageModel : AbstractValidatableModel, IModel
{
    [Required]
    public List<JobMatchModel> Items { get; set; } = [];

    [Required]
    public int Page { get; set; }

    [Required]
    public int PageSize { get; set; }

    [Required]
    public bool HasMore { get; set; }

    [Required]
    public bool HasAvailability { get; set; }
}

/// <summary>The answer of <c>POST candidate/jobs/{jobId}/interest</c>. Repeating the call is harmless: the second answer has <see cref="AlreadyInterested"/> true and the same <see cref="ApplicationId"/>.</summary>
public class JobInterestResultModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid JobId { get; set; }

    /// <summary>The application (ticket) created, or the live one that already existed.</summary>
    [Required]
    public Guid ApplicationId { get; set; }

    /// <summary>False when this call created the application; true when the candidate already had a live one.</summary>
    [Required]
    public bool AlreadyInterested { get; set; }
}
