namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>One margin band, with the sentence that says where its edges are (so the page never hard-codes them).</summary>
public class SpreadBandModel : AbstractValidatableModel, IModel
{
    [Required]
    public MarginBandConstants Band { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public string Description { get; set; } = string.Empty;
}

/// <summary>One client, facility or recruiter of the spread report, or the single "no ..." row for days nobody could be credited with.</summary>
public class SpreadRowModel : AbstractValidatableModel, IModel
{
    /// <summary>The client, facility or recruiter id as text; empty on the "none" row.</summary>
    [Required]
    public string Key { get; set; } = string.Empty;

    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>True for the row of assignments with no client / facility on record, or days with no recruiter on record. Always last.</summary>
    [Required]
    public bool IsUnassigned { get; set; }

    /// <summary>N: assignments that earned spread in the range. Always filled, also when the row is suppressed.</summary>
    [Required]
    public int AssignmentCount { get; set; }

    /// <summary>True when <see cref="AssignmentCount"/> is below the minimum sample size. Then only N is shown: no money, no bands (one person's margin would be on show).</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    /// <summary>The spread earned inside the range. Null when suppressed.</summary>
    public decimal? Spread { get; set; }

    /// <summary>The spread as a weekly run-rate: <see cref="Spread"/> divided by the weeks in the range. Null when suppressed.</summary>
    public decimal? SpreadPerWeek { get; set; }

    /// <summary>Spread as a share of what the same days bill, 0 to 1. Null when suppressed or when the bill could not be worked out.</summary>
    public decimal? MarginShare { get; set; }

    /// <summary>Assignments per band in the order of <see cref="SpreadReportModel.Bands"/> (Thin, Healthy, Strong), by the band on each assignment's last counted day for this row. Empty when suppressed.</summary>
    [Required]
    public List<int> BandCounts { get; set; } = [];

    /// <summary>Weekly run-rate of the spread per band, in the order of <see cref="SpreadReportModel.Bands"/> (the stacked bar). Empty when suppressed.</summary>
    [Required]
    public List<decimal> BandSpreadPerWeek { get; set; } = [];
}

/// <summary>
/// <c>GET analytics/spread</c> (Chunk 62a): "How much spread is running, and where?" The margin (bill rate minus pay rate, times guaranteed hours for an hourly rate) of every assignment that ran in the range, summed per
/// client, facility or recruiter, using the rates in force each day (an extension can change them). An activity report over guaranteed hours and the rates on record: an estimate, not an invoice. Needs ViewRates and ViewAnalytics.
/// </summary>
public class SpreadReportModel : AbstractValidatableModel, IModel
{
    /// <summary>Always Activity.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }

    /// <summary>client, facility or recruiter.</summary>
    [Required]
    public string GroupBy { get; set; } = string.Empty;

    /// <summary>The threshold in force, so the UI can say "fewer than 5" without hard-coding it.</summary>
    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>The margin share below which a deal is thin, 0 to 1.</summary>
    [Required]
    public decimal ThinBelow { get; set; }

    /// <summary>The margin share from which a deal is strong, 0 to 1.</summary>
    [Required]
    public decimal StrongFrom { get; set; }

    [Required]
    public List<SpreadBandModel> Bands { get; set; } = [];

    /// <summary>Assignments that earned spread in the range.</summary>
    [Required]
    public int AssignmentCount { get; set; }

    /// <summary>Assignments that ran in the range but have no usable rates (no rates entered, or an hourly rate without guaranteed hours): they are in no row and no total.</summary>
    [Required]
    public int AssignmentsWithoutRates { get; set; }

    /// <summary>True when fewer than the minimum sample of assignments earned spread: the whole report is then reduced to N.</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    public decimal? TotalSpread { get; set; }

    public decimal? TotalSpreadPerWeek { get; set; }

    public decimal? TotalMarginShare { get; set; }

    /// <summary>Assignments per band over the whole report, in the order of <see cref="Bands"/>; empty when suppressed.</summary>
    [Required]
    public List<int> BandCounts { get; set; } = [];

    /// <summary>Most spread first, suppressed rows after the others, the "none" row last.</summary>
    [Required]
    public List<SpreadRowModel> Rows { get; set; } = [];
}
