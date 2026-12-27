namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

/// <summary>One of my open jobs with the number of candidates in every stage of its pipeline (<c>GET recruiter/jobs</c>).</summary>
public class RecruiterJobModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string Title { get; set; } = string.Empty;

    public string? Location { get; set; }

    public string? Facility { get; set; }

    /// <summary>Chunk 57b: the id of the facility record behind <see cref="Facility"/> (the text is the facility's name), null for a job that has only text. Additive: the text stays.</summary>
    public Guid? FacilityId { get; set; }

    /// <summary>Chunk 57b: the client (health system, hospital, clinic or MSP) the facility belongs to; null with no facility record.</summary>
    public Guid? ClientId { get; set; }

    public string? Specialty { get; set; }

    [Required]
    public bool IsConfidential { get; set; }

    /// <summary>True when I am the job's <c>RecruiterUserId</c>.</summary>
    [Required]
    public bool IsOwner { get; set; }

    /// <summary>My <c>JobRoleActor</c> roles on the job.</summary>
    [Required]
    public List<JobRoleConstants> MyRoles { get; set; } = [];

    /// <summary>Candidates in an Active stage (what the app shows as "N in pipeline").</summary>
    [Required]
    public int ActiveCount { get; set; }

    /// <summary>Every stage of the job's pipeline in order, with its count (closed stages follow the board's auto-hide rule).</summary>
    [Required]
    public List<RecruiterStageCountModel> Stages { get; set; } = [];
}

/// <summary>A stage of a pipeline with the number of candidates in it.</summary>
public class RecruiterStageCountModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid StageId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public int Ordinal { get; set; }

    [Required]
    public StageKindConstants Kind { get; set; }

    public int? TargetDays { get; set; }

    [Required]
    public int Count { get; set; }
}

/// <summary>The job board: the stage tabs with their counts and one page of the selected stage's cards (<c>GET recruiter/jobs/{jobId}/board</c>).</summary>
public class RecruiterJobBoardModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    /// <summary>The stage whose cards are in <see cref="Cards"/>.</summary>
    [Required]
    public Guid SelectedStageId { get; set; }

    [Required]
    public List<RecruiterStageCountModel> Stages { get; set; } = [];

    /// <summary>The selected stage's cards: oldest in the stage first for open stages (the most urgent on top), newest first for Hired, Rejected and Withdrawn.</summary>
    [Required]
    public List<RecruiterTicketCardModel> Cards { get; set; } = [];

    /// <summary>The 1-based page of <see cref="Cards"/>.</summary>
    [Required]
    public int Page { get; set; }

    [Required]
    public int PageSize { get; set; }

    [Required]
    public bool HasMore { get; set; }

    /// <summary>The reasons a candidate can be rejected with (for the swipe-left sheet).</summary>
    [Required]
    public List<RecruiterRejectReasonModel> RejectReasons { get; set; } = [];
}
