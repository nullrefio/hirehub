namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>One row of the demand heat grid: a specialty.</summary>
public class DemandRowModel : AbstractValidatableModel, IModel
{
    /// <summary>The specialty as the jobs spell it (trimmed; spellings that differ only by case are merged under the first in alphabetical order). "~none~" on the "No specialty" row (see <see cref="DemandRowModel.IsUnspecified"/>). Otherwise the value to filter the job list by.</summary>
    [Required]
    public string Key { get; set; } = string.Empty;

    /// <summary>Display name: the specialty, or "No specialty".</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>True for the row that holds jobs with no specialty text. Always last.</summary>
    [Required]
    public bool IsUnspecified { get; set; }

    /// <summary>Open openings in this row, all states.</summary>
    [Required]
    public int OpenOpenings { get; set; }

    /// <summary>Open jobs in this row (jobs with at least one open opening).</summary>
    [Required]
    public int JobCount { get; set; }
}

/// <summary>One column of the demand heat grid: a US state, or the "Unknown state" column.</summary>
public class DemandColumnModel : AbstractValidatableModel, IModel
{
    /// <summary>The two-letter state code ("TX", "DC"), or "unknown" on the Unknown-state column.</summary>
    [Required]
    public string Key { get; set; } = string.Empty;

    /// <summary>Display name: the state code, or "Unknown state".</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>True for the column that holds jobs whose location does not end in a US state or DC code. Never guessed. Always last.</summary>
    [Required]
    public bool IsUnknown { get; set; }

    /// <summary>Open openings in this column, all specialties.</summary>
    [Required]
    public int OpenOpenings { get; set; }

    /// <summary>Open jobs in this column.</summary>
    [Required]
    public int JobCount { get; set; }
}

/// <summary>One non-empty cell of the grid. A cell that is not listed is zero.</summary>
public class DemandCellModel : AbstractValidatableModel, IModel
{
    /// <summary><see cref="DemandRowModel.Key"/>.</summary>
    [Required]
    public string RowKey { get; set; } = string.Empty;

    /// <summary><see cref="DemandColumnModel.Key"/>.</summary>
    [Required]
    public string ColumnKey { get; set; } = string.Empty;

    [Required]
    public int OpenOpenings { get; set; }

    [Required]
    public int JobCount { get; set; }
}

/// <summary>
/// <c>GET analytics/demand</c> (Chunk 55d): "Where is demand?" The open openings of open jobs, counted by specialty (rows) and US state (columns, read from the end of <c>Job.Location</c>; jobs without a recognisable state go to the
/// Unknown-state column). A snapshot of now. These are counts of job openings, not of people, so the small-N rule does not apply.
/// </summary>
public class DemandReportModel : AbstractValidatableModel, IModel
{
    /// <summary>Always Snapshot.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    /// <summary>The grouping that was applied; always "specialty,state" for now.</summary>
    [Required]
    public string GroupBy { get; set; } = string.Empty;

    /// <summary>Open openings in the whole grid.</summary>
    [Required]
    public int OpenOpeningCount { get; set; }

    /// <summary>Open jobs in the whole grid.</summary>
    [Required]
    public int OpenJobCount { get; set; }

    /// <summary>Most open openings first, then by name; "No specialty" last.</summary>
    [Required]
    public List<DemandRowModel> Rows { get; set; } = [];

    /// <summary>Most open openings first, then by code; "Unknown state" last.</summary>
    [Required]
    public List<DemandColumnModel> Columns { get; set; } = [];

    /// <summary>Only the cells with at least one open opening.</summary>
    [Required]
    public List<DemandCellModel> Cells { get; set; } = [];
}
