namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>One thing the cross-tab can be split by (a row or a column): its key in the query and its name on the page.</summary>
public class CrossTabDimensionModel : AbstractValidatableModel, IModel
{
    /// <summary>specialty, state, facility, client, recruiter, stage or source.</summary>
    [Required]
    public string Key { get; set; } = string.Empty;

    [Required]
    public string Name { get; set; } = string.Empty;
}

/// <summary>One row or one column of the cross-tab.</summary>
public class CrossTabHeaderModel : AbstractValidatableModel, IModel
{
    /// <summary>Unique within the rows (or within the columns). The catch-all values use <c>~none~</c> and <c>~other~</c>.</summary>
    [Required]
    public string Key { get; set; } = string.Empty;

    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>True for the "No specialty", "Unknown state", "Unassigned" ... value and for the folded-together "Other" value. Always last.</summary>
    [Required]
    public bool IsCatchAll { get; set; }

    /// <summary>True when <see cref="Total"/> is below the minimum sample size: the total is withheld so a small group is not on show.</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    /// <summary>Tickets in this row (or column) in all. Null when <see cref="IsSuppressed"/>.</summary>
    public int? Total { get; set; }
}

/// <summary>One non-empty cell. An empty cell is not listed (it is zero).</summary>
public class CrossTabCellModel : AbstractValidatableModel, IModel
{
    [Required]
    public string RowKey { get; set; } = string.Empty;

    [Required]
    public string ColumnKey { get; set; } = string.Empty;

    /// <summary>True when the cell holds fewer tickets than the minimum sample size (and at least one): only "fewer than N" is shown.</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    /// <summary>Tickets in the cell. Null when <see cref="IsSuppressed"/>.</summary>
    public int? Count { get; set; }
}

/// <summary>
/// <c>GET analytics/cross-tab</c> (Chunk 63a): "How do two things split my applications?" Tickets that applied in the range, counted by any two of specialty, state, facility, client, recruiter, stage and source. A cohort
/// report like the job-board yield: each ticket is placed by what is true of it and its job now (its stage now, its recruiter now). Counts of tickets, so the small-N rule applies: a cell, a row total or a column total
/// under the minimum sample size is withheld, and a report with fewer tickets than that in all shows only its N.
/// </summary>
public class CrossTabReportModel : AbstractValidatableModel, IModel
{
    /// <summary>Always Cohort.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }

    /// <summary>The dimension of the rows (a key of <see cref="Dimensions"/>).</summary>
    [Required]
    public string RowDimension { get; set; } = string.Empty;

    /// <summary>The dimension of the columns (a key of <see cref="Dimensions"/>).</summary>
    [Required]
    public string ColumnDimension { get; set; } = string.Empty;

    /// <summary>Every dimension the page may offer, in display order.</summary>
    [Required]
    public List<CrossTabDimensionModel> Dimensions { get; set; } = [];

    /// <summary>N: tickets that applied in the range and are visible to the caller. Always filled.</summary>
    [Required]
    public int TicketCount { get; set; }

    /// <summary>True when <see cref="TicketCount"/> is below the minimum sample size. Then only N is shown: no rows, columns or cells.</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>How many non-empty cells were withheld for being under the minimum sample size.</summary>
    [Required]
    public int WithheldCellCount { get; set; }

    /// <summary>The most rows (or columns) listed; the rest are folded into one "Other" value.</summary>
    [Required]
    public int MaxHeaders { get; set; }

    /// <summary>Biggest first; catch-all values last. Empty when suppressed.</summary>
    [Required]
    public List<CrossTabHeaderModel> Rows { get; set; } = [];

    /// <summary>Biggest first; catch-all values last. Empty when suppressed.</summary>
    [Required]
    public List<CrossTabHeaderModel> Columns { get; set; } = [];

    /// <summary>The non-empty cells. Empty when suppressed.</summary>
    [Required]
    public List<CrossTabCellModel> Cells { get; set; } = [];
}
