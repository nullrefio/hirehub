namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>
/// Chunk 64a: "How much GP is already contracted for the next N weeks, and what could ending assignments add?" Weeks are Monday to Sunday (UTC); week one is the current week in full. All money is an estimate from guaranteed hours and the rates on record
/// (<c>SpreadRules</c>). Every money field is null when <see cref="RatesHidden"/> or <see cref="IsSuppressed"/>; the counts stay.
/// </summary>
public class BookedGpReportModel : AbstractValidatableModel, IModel
{
    /// <summary>Snapshot: the books as they stand today.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    [Required]
    public DateOnly Today { get; set; }

    [Required]
    public int WeekCount { get; set; }

    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>True when the caller lacks ViewRates: the counts are filled and every money field is null.</summary>
    [Required]
    public bool RatesHidden { get; set; }

    /// <summary>True when fewer than <see cref="MinimumSampleSize"/> assignments have usable rates in the horizon. Then money is null and N is kept.</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    /// <summary>N: assignments with usable rates that run in the horizon.</summary>
    [Required]
    public int AssignmentCount { get; set; }

    /// <summary>Assignments that run in the horizon but give no margin on any day (no rates, or an hourly rate without hours). Never guessed.</summary>
    [Required]
    public int AssignmentsWithoutRates { get; set; }

    /// <summary>Assignments in the upside band: live, ending inside the horizon, not marked "not interested" or "placed elsewhere".</summary>
    [Required]
    public int EndingCount { get; set; }

    /// <summary>The share (0 to 1) of ended assignments of the last 12 months that were extended. Null under the minimum sample size.</summary>
    public decimal? ExtensionRate { get; set; }

    /// <summary>Ended assignments of the last 12 months (the denominator of <see cref="ExtensionRate"/>).</summary>
    [Required]
    public int EndedCount { get; set; }

    /// <summary>Of those, how many were extended at least once.</summary>
    [Required]
    public int ExtendedCount { get; set; }

    public decimal? TotalContracted { get; set; }

    public decimal? TotalUpside { get; set; }

    /// <summary>Contracted plus upside times the extension rate. Null when <see cref="ExtensionRate"/> is null.</summary>
    public decimal? TotalExpected { get; set; }

    [Required]
    public List<BookedGpWeekModel> Weeks { get; set; } = [];
}

/// <summary>One Monday-to-Sunday week of the booked GP report.</summary>
public class BookedGpWeekModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateOnly WeekStart { get; set; }

    [Required]
    public DateOnly WeekEnd { get; set; }

    /// <summary>Assignments with at least one rated day this week.</summary>
    [Required]
    public int ContractedCount { get; set; }

    /// <summary>Assignments that add upside this week (a four-week extension of an assignment in the upside band).</summary>
    [Required]
    public int EndingCount { get; set; }

    public decimal? Contracted { get; set; }

    public decimal? Upside { get; set; }

    public decimal? Expected { get; set; }
}

/// <summary>Chunk 64a: how many clinicians are on billing in each week (worked weeks behind, booked weeks ahead). Counts only, no money.</summary>
public class HeadsOnBillingReportModel : AbstractValidatableModel, IModel
{
    /// <summary>Activity: it covers a range.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    /// <summary>A Monday.</summary>
    [Required]
    public DateOnly From { get; set; }

    /// <summary>A Sunday.</summary>
    [Required]
    public DateOnly To { get; set; }

    [Required]
    public DateOnly Today { get; set; }

    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>True when fewer than <see cref="MinimumSampleSize"/> distinct clinicians are on billing in the whole range. Then the weekly counts are null and only <see cref="CandidateCount"/> is shown.</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    /// <summary>Distinct clinicians over the whole range.</summary>
    [Required]
    public int CandidateCount { get; set; }

    [Required]
    public List<HeadsOnBillingWeekModel> Weeks { get; set; } = [];
}

/// <summary>One week of the heads-on-billing report.</summary>
public class HeadsOnBillingWeekModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateOnly WeekStart { get; set; }

    [Required]
    public DateOnly WeekEnd { get; set; }

    [Required]
    public bool IsCurrent { get; set; }

    /// <summary>The week starts after today: booked, not yet worked.</summary>
    [Required]
    public bool IsFuture { get; set; }

    /// <summary>Distinct clinicians with a non-cancelled assignment covering at least one day of the week. Null when the report is suppressed.</summary>
    public int? Heads { get; set; }
}
