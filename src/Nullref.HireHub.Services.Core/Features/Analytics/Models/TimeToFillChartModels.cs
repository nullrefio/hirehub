namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>Chunk 63c: one hire on the time-to-fill control chart. Carries no candidate name: the page links by ticket id through the ordinary permission-checked ticket lookup.</summary>
public class TimeToFillChartPointModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid TicketId { get; set; }

    /// <summary>The day (UTC) the ticket was hired.</summary>
    [Required]
    public DateOnly HireDate { get; set; }

    /// <summary>Days from the start of the basis to the hire, two decimals.</summary>
    [Required]
    public double Days { get; set; }

    /// <summary>"Applied" (applied to hired) or "Submitted" (submitted to the client to hired; used when the ticket's pipeline has a Submitted-to-client stage and the ticket went through it).</summary>
    [Required]
    public string Basis { get; set; } = string.Empty;

    /// <summary>True when the days fall outside the Tukey fences (1.5 interquartile ranges beyond the quartiles) of this report's hires.</summary>
    [Required]
    public bool IsOutlier { get; set; }

    /// <summary>Mean of this hire and the 9 before it (hires are in hire order); null for the first 9, so the line only starts once it is a real 10-hire average.</summary>
    public double? RollingAverageDays { get; set; }

    /// <summary>Sample standard deviation of the same 10 hires; the control band is the rolling average plus and minus one of these.</summary>
    public double? RollingStdDevDays { get; set; }
}

/// <summary>Chunk 63c: the hires of a date range as a control chart (one dot per hire).</summary>
public class TimeToFillChartReportModel : AbstractValidatableModel, IModel
{
    /// <summary>Always Activity: a hire is placed by the day it happened.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }

    /// <summary>N: hires inside the range. Always filled, also when suppressed.</summary>
    [Required]
    public int HireCount { get; set; }

    /// <summary>True when <see cref="HireCount"/> is below the minimum sample size; then the points and every statistic are empty/null, because each dot is one ticket.</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>The size of the rolling window (10).</summary>
    [Required]
    public int RollingWindow { get; set; }

    /// <summary>Mean days across all hires; null when suppressed.</summary>
    public double? AverageDays { get; set; }

    /// <summary>Sample standard deviation across all hires; null when suppressed.</summary>
    public double? StdDevDays { get; set; }

    /// <summary>Hires flagged <see cref="TimeToFillChartPointModel.IsOutlier"/>.</summary>
    [Required]
    public int OutlierCount { get; set; }

    /// <summary>Hires counted from the submittal to the client rather than from the application.</summary>
    [Required]
    public int SubmittedBasisCount { get; set; }

    /// <summary>Points in hire order (oldest first); empty when suppressed.</summary>
    [Required]
    public List<TimeToFillChartPointModel> Points { get; set; } = [];
}
