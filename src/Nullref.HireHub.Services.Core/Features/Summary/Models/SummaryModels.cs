namespace Nullref.HireHub.Services.Core.Features.Summary.Models;

/// <summary>What a summary describes (Chunk 57b). Grouping enum (CONVENTIONS.md A3).</summary>
public enum SummaryScopeConstants
{
    Client = 0,
    Job = 1,
}

/// <summary>How many active candidates sit in stages of one milestone (the donut). Response-only.</summary>
public class SummaryStageCountModel : IModel
{
    [Required]
    public StageMilestoneConstants Milestone { get; set; }

    [Required]
    public int Count { get; set; }
}

/// <summary>One open job in a client summary (the Jobs tab) or the job itself in a job summary. Response-only.</summary>
public class SummaryJobModel : IModel
{
    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string Title { get; set; } = string.Empty;

    [Required]
    public bool IsOpen { get; set; }

    public string? FacilityName { get; set; }

    /// <summary>Approved, opened and still unfilled openings of the job.</summary>
    [Required]
    public int OpenOpeningCount { get; set; }

    /// <summary>Candidates the caller may see who are live in the job's pipeline (stage kind Active).</summary>
    [Required]
    public int ActiveCandidateCount { get; set; }
}

/// <summary>One running placement (the Placements tab): a name, a job and the last day. No rate, margin or contact detail. Response-only.</summary>
public class SummaryPlacementModel : IModel
{
    [Required]
    public Guid AssignmentId { get; set; }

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

    public string? FacilityName { get; set; }

    /// <summary>The last day worked, inclusive.</summary>
    [Required]
    public DateOnly EndDate { get; set; }

    /// <summary>Whole days from today to <see cref="EndDate"/> (0 on the last day).</summary>
    [Required]
    public int DaysLeft { get; set; }
}

/// <summary>
/// The Summary tab of a client or a job (Chunk 57b, AGENCY-WORKFLOW-PLAN.md): the five cards (open work, candidates by stage, active placements, ending soon, required credentials) plus the submittals still waiting for
/// the client. Every figure is limited to what the caller may see: a confidential job the caller cannot see is not counted and its candidates are not counted; for a job the caller cannot see the summary is a 404. No rate,
/// margin or demographic field. Response-only.
/// </summary>
public class SummaryModel : IModel
{
    [Required]
    public SummaryScopeConstants Scope { get; set; }

    /// <summary>The client's or the job's id.</summary>
    [Required]
    public Guid ScopeId { get; set; }

    /// <summary>The client's name or the job's title.</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>Open jobs at the client's facilities (a job summary: 1 when the job is open, else 0).</summary>
    [Required]
    public int OpenJobCount { get; set; }

    /// <summary>Openings of those jobs that are approved, opened and not yet filled or closed.</summary>
    [Required]
    public int OpenOpeningCount { get; set; }

    /// <summary>Live candidates (stage kind Active) on those jobs; on hold, hired, rejected and withdrawn are not counted. The sum of <see cref="CandidatesByStage"/>.</summary>
    [Required]
    public int ActiveCandidateCount { get; set; }

    /// <summary>Live candidates by milestone, funnel order, milestones with none left out.</summary>
    [Required]
    public List<SummaryStageCountModel> CandidatesByStage { get; set; } = [];

    /// <summary>Placements running today (started, last day not passed, not ended early or cancelled).</summary>
    [Required]
    public int ActivePlacementCount { get; set; }

    /// <summary>Running placements whose last day is within <see cref="EndingSoonDays"/> days (the 54c ending-soon queue's rule).</summary>
    [Required]
    public int EndingSoonCount { get; set; }

    [Required]
    public int EndingSoonDays { get; set; }

    /// <summary>Submittals still waiting for the client (status Sent or Client reviewing), any age.</summary>
    [Required]
    public int SubmittalsAwaitingCount { get; set; }

    /// <summary>Of those, the ones sent more than <see cref="NoReplyAfterHours"/> hours ago (<c>Company.SubmittalFeedbackHours</c>, Chunk 58b) ("No reply 3d").</summary>
    [Required]
    public int SubmittalsNoReplyCount { get; set; }

    [Required]
    public int NoReplyAfterHours { get; set; }

    /// <summary>Distinct credential types required. A client's summary counts what its open jobs require plus everything the client and its facilities require; a job's summary counts that job's requirements merged with its client's and facility's (Chunk 57c), and is zero for a job that is not open.</summary>
    [Required]
    public int RequiredCredentialCount { get; set; }

    /// <summary>The latest of: a candidate entering a stage on these jobs, a submittal sent, a client answer. Null when there has been none.</summary>
    public DateTime? LastActivityAt { get; set; }

    /// <summary>The open jobs (a job summary: the job), by title, at most <see cref="SummaryRules.MaxListRows"/>.</summary>
    [Required]
    public List<SummaryJobModel> Jobs { get; set; } = [];

    [Required]
    public bool JobsTruncated { get; set; }

    /// <summary>Running placements, soonest ending first, at most <see cref="SummaryRules.MaxListRows"/>.</summary>
    [Required]
    public List<SummaryPlacementModel> Placements { get; set; } = [];

    [Required]
    public bool PlacementsTruncated { get; set; }
}
