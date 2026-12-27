namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>One stage band of the cumulative flow chart. The list of these is in pipeline order (<see cref="Ordinal"/>) and the
/// <see cref="StageFlowDayModel.Counts"/> of every day line up with it position for position.</summary>
public class StageFlowStageModel
{
    public Guid StageId { get; set; }
    public string StageName { get; set; } = string.Empty;
    public int Ordinal { get; set; }
    public StageKindConstants Kind { get; set; }
}

/// <summary>Tickets per stage at the end of one day (UTC).</summary>
public class StageFlowDayModel
{
    public DateOnly Date { get; set; }

    /// <summary>Tickets sitting in each stage at the end of <see cref="Date"/>. <c>Counts[i]</c> belongs to
    /// <c>StageFlowReportModel.Stages[i]</c>. Always as long as the stage list.</summary>
    public List<int> Counts { get; set; } = [];
}

/// <summary>Chunk 52f: the cumulative flow report for one job, rebuilt by replaying <c>TicketStageTransition</c>.</summary>
public class StageFlowReportModel
{
    /// <summary>Always Activity: it is a day-by-day count over the requested range (TIER0-CHUNK20-SPEC.md Decision 3).</summary>
    public ReportTypeConstants ReportType { get; set; }

    public Guid JobId { get; set; }
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }

    /// <summary>N: how many distinct (not deleted) tickets of the job were in the pipeline at the end of at least one day in the range.
    /// Always filled, also when the report is suppressed.</summary>
    public int TicketCount { get; set; }

    /// <summary>True when <see cref="TicketCount"/> is below <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/>. Then
    /// <see cref="Days"/> is empty (per-stage counts of a job this small point at single people); <see cref="Stages"/> is still listed.</summary>
    public bool IsSuppressed { get; set; }

    /// <summary>The threshold in force, so the UI can say "fewer than 5" without hard-coding it.</summary>
    public int MinimumSampleSize { get; set; }

    /// <summary>Every stage of the job's pipeline, in pipeline order.</summary>
    public List<StageFlowStageModel> Stages { get; set; } = [];

    /// <summary>One entry per day from <see cref="From"/> to <see cref="To"/> inclusive; empty when suppressed.</summary>
    public List<StageFlowDayModel> Days { get; set; } = [];
}

/// <summary>One completed stay of one ticket in the stage. Deliberately carries no candidate name: the UI links by ticket id through the
/// ordinary permission-checked ticket lookup.</summary>
public class StageDurationPointModel
{
    public Guid TicketId { get; set; }

    /// <summary>The day (UTC) the ticket left the stage.</summary>
    public DateOnly ExitDate { get; set; }

    /// <summary>Whole and fractional days between entering and leaving the stage.</summary>
    public double DaysInStage { get; set; }

    /// <summary>Mean of this point and the 9 before it (points are in exit order); null for the first 9 points, so the line only starts once it is a
    /// real 10-point average.</summary>
    public double? RollingAverageDays { get; set; }
}

/// <summary>Chunk 52f: the completed stays in one stage of one job, for the time-in-stage scatter.</summary>
public class StageDurationsReportModel
{
    /// <summary>Always Activity: stays are placed by the day they ended.</summary>
    public ReportTypeConstants ReportType { get; set; }

    public Guid JobId { get; set; }
    public Guid StageId { get; set; }
    public string StageName { get; set; } = string.Empty;
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }

    /// <summary>The stage's own target (<c>PipelineStage.TargetDays</c>), for the dashed reference line; null when none is set.</summary>
    public int? TargetDays { get; set; }

    /// <summary>N: completed stays that ended inside the range. Always filled, also when suppressed.</summary>
    public int StayCount { get; set; }

    /// <summary>True when <see cref="StayCount"/> is below the minimum sample size; then <see cref="Points"/> and <see cref="AverageDays"/> are
    /// empty/null, because each point is one named-by-id ticket and a mean of two or three of them is not a statistic.</summary>
    public bool IsSuppressed { get; set; }

    public int MinimumSampleSize { get; set; }

    /// <summary>The size of the rolling window (10).</summary>
    public int RollingWindow { get; set; }

    /// <summary>Mean days in stage across all points; null when suppressed or empty.</summary>
    public double? AverageDays { get; set; }

    /// <summary>Points in exit order (oldest first); empty when suppressed.</summary>
    public List<StageDurationPointModel> Points { get; set; } = [];
}
