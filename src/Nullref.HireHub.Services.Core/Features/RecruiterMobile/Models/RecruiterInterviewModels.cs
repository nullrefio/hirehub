namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

/// <summary>The query of <c>GET recruiter/interviews</c>: the window (UTC instants) of interviews to list. Without <see cref="From"/> it starts now; without
/// <see cref="To"/> it ends seven days after <see cref="From"/>. A window is at most <c>RecruiterInterviewService.MaxWindowDays</c> days.</summary>
public class MobileInterviewsQueryModel : AbstractValidatableModel, IModel
{
    public DateTime? From { get; set; }

    public DateTime? To { get; set; }
}

/// <summary>My interview schedule (<c>GET recruiter/interviews</c>): the interviews I am on that start inside the window, in time order, plus every
/// scorecard I still owe (the same rule as the Today list), whatever the window.</summary>
public class RecruiterInterviewsModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateTime From { get; set; }

    [Required]
    public DateTime To { get; set; }

    [Required]
    public List<RecruiterInterviewModel> Items { get; set; } = [];

    /// <summary>Finished interviews of mine with a kit and no submitted scorecard, the oldest first (at most 50).</summary>
    [Required]
    public List<RecruiterInterviewModel> ScorecardsDue { get; set; } = [];
}

public enum InterviewScorecardStateConstants
{
    /// <summary>The interview has no kit, so there is nothing to fill in.</summary>
    NotAvailable = 0,

    /// <summary>There is a kit and I have not started.</summary>
    NotStarted = 1,

    Draft = 2,

    Submitted = 3,
}

/// <summary>One interview of mine, with the candidate summary and the state of my scorecard.</summary>
public class RecruiterInterviewModel : AbstractValidatableModel, IModel
{
    /// <summary>The key of the scorecard routes too.</summary>
    [Required]
    public Guid InterviewPanelId { get; set; }

    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string CandidateName { get; set; } = string.Empty;

    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    [Required]
    public string StageName { get; set; } = string.Empty;

    [Required]
    public DateTime ScheduledStart { get; set; }

    [Required]
    public DateTime ScheduledEnd { get; set; }

    /// <summary>An address or a meeting link (free text, as on the web).</summary>
    public string? Location { get; set; }

    /// <summary>The location when it is an http(s) link the app can open; null otherwise.</summary>
    public string? JoinUrl { get; set; }

    /// <summary>Names of the other interviewers.</summary>
    [Required]
    public List<string> OtherInterviewers { get; set; } = [];

    [Required]
    public InterviewScorecardStateConstants ScorecardState { get; set; }

    /// <summary>True when the interview is over, there is a kit and my scorecard is not submitted.</summary>
    [Required]
    public bool ScorecardDue { get; set; }
}
