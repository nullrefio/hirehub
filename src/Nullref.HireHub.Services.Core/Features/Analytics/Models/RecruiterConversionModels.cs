namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>One step of the stepped funnel, in display order (Submittals, Interviews, Offers, Starts). The step is the same <see cref="DeskMetricConstants"/> My Desk uses, with the same milestone mapping.</summary>
public class RecruiterConversionStepModel : AbstractValidatableModel, IModel
{
    [Required]
    public DeskMetricConstants Step { get; set; }

    /// <summary>Display name ("Submittals").</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>One sentence saying which milestones the step stands for.</summary>
    [Required]
    public string Description { get; set; } = string.Empty;
}

/// <summary>
/// One step's progress against the recruiter's weekly target over the report's range (Chunk 62b). The target is the weekly figure in force each day of the range, added up as (weekly target / 7) per day, so a 30-day range of a
/// 10-a-week target is 42.86. Only steps that have a target appear.
/// </summary>
public class RecruiterTargetProgressModel : AbstractValidatableModel, IModel
{
    [Required]
    public DeskMetricConstants Metric { get; set; }

    /// <summary>The weekly target in force on the last day of the range (what the Targets page shows).</summary>
    [Required]
    public decimal PerWeek { get; set; }

    /// <summary>The target scaled to the range, two decimals.</summary>
    [Required]
    public decimal Target { get; set; }

    /// <summary>True when any day of the range used the recruiter's own target, false when it was all the team default.</summary>
    [Required]
    public bool IsPersonal { get; set; }

    /// <summary>The recruiter's count of this step in the range. Null when the row is suppressed (fewer than the minimum sample of submittals): the target is shown, the result is not.</summary>
    public int? Actual { get; set; }

    /// <summary>Actual over <see cref="Target"/> as a whole percent (it can pass 100). Null when the row is suppressed.</summary>
    public decimal? PercentOfTarget { get; set; }
}

/// <summary>One recruiter's row of the conversion leaderboard, or the single "Unassigned" row for movements nobody could be credited with.</summary>
public class RecruiterConversionRowModel : AbstractValidatableModel, IModel
{
    /// <summary>The recruiter (a user account); null on the Unassigned row.</summary>
    public Guid? RecruiterUserId { get; set; }

    /// <summary>The recruiter's name, or "Unassigned" on the Unassigned row.</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>True for the row that holds applications that reached a step while no recruiter was on record (neither on the job at that moment, nor on the ticket, nor as the job's recruiter now). Always last.</summary>
    [Required]
    public bool IsUnassigned { get; set; }

    /// <summary>N: the recruiter's submittals in the range. Always filled, also when the row is suppressed.</summary>
    [Required]
    public int SubmittalCount { get; set; }

    /// <summary>True when <see cref="SubmittalCount"/> is below the minimum sample size. Then only N is shown: no per-step counts, no placements, no ratio (52f rule).</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    /// <summary>Counts per step in the order of <see cref="RecruiterConversionReportModel.Steps"/> (Submittals, Interviews, Offers, Starts); always four when present. Empty when the row is suppressed.</summary>
    [Required]
    public List<int> StepCounts { get; set; } = [];

    /// <summary>Starts (placements recorded in the range). Null when suppressed.</summary>
    public int? PlacementCount { get; set; }

    /// <summary>Interviews / submittals, 0 to 1 (it can pass 1 after a hand-over: the interview is credited to whoever held the job when it happened, the submittal to whoever held it then). Null when suppressed.</summary>
    public decimal? SubmitToInterviewRatio { get; set; }

    /// <summary>Chunk 62b: progress against the recruiter's weekly targets, one entry per step that has one. Empty when the tenant has no targets, and always empty on the Unassigned row.</summary>
    [Required]
    public List<RecruiterTargetProgressModel> Targets { get; set; } = [];

    /// <summary>Chunk 65a: median days from an opening (or a job with none) to the first submittal, over the samples whose first submittal fell in the range and was credited to this recruiter at that moment. Null when fewer than the minimum sample size, when the row is suppressed, or when there are none.</summary>
    public decimal? SpeedToSubmitDays { get; set; }

    /// <summary>Chunk 65a: N of <see cref="SpeedToSubmitDays"/>. Always filled, also when the row is suppressed.</summary>
    [Required]
    public int SpeedToSubmitCount { get; set; }
}

/// <summary>
/// <c>GET analytics/recruiter-conversion</c> (Chunk 55b): "Who converts submittals to interviews, and who needs help?" Per recruiter, how many applications first reached each step in the range, credited to the recruiter
/// who held the job at the moment it happened (see <c>RecruiterConversionRules</c>). An activity report (grouped by when the step happened), so a ratio mixes people who reached different steps in the same window: it is a
/// conversation starter, not a verdict, and it does not account for the difficulty of the jobs or the mix of specialties.
/// </summary>
public class RecruiterConversionReportModel : AbstractValidatableModel, IModel
{
    /// <summary>Always Activity.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }

    /// <summary>The threshold in force, so the UI can say "fewer than 5" without hard-coding it.</summary>
    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>The four steps in display order.</summary>
    [Required]
    public List<RecruiterConversionStepModel> Steps { get; set; } = [];

    /// <summary>The whole team (suppressed rows and Unassigned included) per step, in the order of <see cref="Steps"/>.</summary>
    [Required]
    public List<int> TeamStepCounts { get; set; } = [];

    /// <summary>Team interviews / team submittals; null when the team has fewer than the minimum sample of submittals.</summary>
    public decimal? TeamSubmitToInterviewRatio { get; set; }

    /// <summary>Chunk 62b: true when at least one row carries a target, so the page shows its "against target" table. False (and every row's <c>Targets</c> empty) when no targets are set: the report looks as it did.</summary>
    [Required]
    public bool HasTargets { get; set; }

    /// <summary>Chunk 65a: the team's median speed to submit (every sample whose first submittal fell in the range, Unassigned included); null under the minimum sample size.</summary>
    public decimal? TeamSpeedToSubmitDays { get; set; }

    /// <summary>Recruiters sorted by placements (most first), then offers, interviews, submittals and name; suppressed rows after the others; the Unassigned row last.</summary>
    [Required]
    public List<RecruiterConversionRowModel> Recruiters { get; set; } = [];
}
