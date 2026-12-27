namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>One application source of the cost-per-source report (Chunk 69): what was spent on it, what it produced and what each costs. Money fields are null without ViewRates, and null (never zero) when no spend was entered.</summary>
public class SourceRoiRowModel : AbstractValidatableModel, IModel
{
    /// <summary>What the Source yield report groups on (<c>client:{id}</c> or <c>source:{lower-case text}</c>).</summary>
    [Required]
    public string SourceKey { get; set; } = string.Empty;

    /// <summary>The integration client's name, else the source text as typed (case-insensitively merged).</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public bool IsIntegrationClient { get; set; }

    public Guid? IntegrationClientId { get; set; }

    /// <summary>N: tickets of this source that applied in the months. Always filled, also when the source is suppressed.</summary>
    [Required]
    public int ApplicationCount { get; set; }

    /// <summary>True for 1 to 4 applications: then the counts, the cost-per figures and the gross profit are withheld (the spend is shown: it describes no person). A source with spend and no applications is not suppressed.</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    /// <summary>Applications whose furthest point was Submitted, Interviewed, Offered or Placed. Null when suppressed.</summary>
    public int? SubmittalCount { get; set; }

    /// <summary>Applications with a non-cancelled assignment that has started (start date today or earlier). Null when suppressed.</summary>
    public int? StartCount { get; set; }

    /// <summary>The spend entered for the months. Null without ViewRates, when no spend was entered, or when two currencies were mixed (<see cref="HasMixedCurrency"/>).</summary>
    public decimal? Spend { get; set; }

    /// <summary>How many of the report's months have spend entered for this source (0 without ViewRates).</summary>
    [Required]
    public int MonthsWithSpend { get; set; }

    /// <summary>True when the spend rows in the months are in more than one currency; they are not summed.</summary>
    [Required]
    public bool HasMixedCurrency { get; set; }

    /// <summary>Spend divided by <see cref="ApplicationCount"/>; null when there is no spend figure or no application.</summary>
    public decimal? CostPerApplication { get; set; }

    public decimal? CostPerSubmittal { get; set; }

    /// <summary>The number the card is about: spend divided by starts. Null with no spend figure or no start.</summary>
    public decimal? CostPerStart { get; set; }

    /// <summary>Gross profit earned so far by the started assignments (the spread estimate of Chunk 62a, to today). Null without ViewRates, when suppressed, or when every start lacks rates.</summary>
    public decimal? GrossProfit { get; set; }

    /// <summary>Gross profit divided by spend; null when either is null or the spend is zero.</summary>
    public decimal? GpPerDollar { get; set; }
}

/// <summary>
/// <c>GET analytics/source-roi</c> (Chunk 69): "What does a start cost us from each job board, and which boards pay off?" The Source yield cohort (tickets by the day they applied, same source grouping and confidential-job rule) over whole
/// months, against the monthly spend entered under Admin, Source Spend. Spend, the three cost-per figures, gross profit and gross profit per dollar need ViewRates; without it they are null and <see cref="CanViewMoney"/> is false.
/// </summary>
public class SourceRoiReportModel : AbstractValidatableModel, IModel
{
    /// <summary>Always Cohort.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    /// <summary>The first day of the first month.</summary>
    [Required]
    public DateOnly From { get; set; }

    /// <summary>The last day of the last month.</summary>
    [Required]
    public DateOnly To { get; set; }

    /// <summary>How many whole months the report covers (1 to 12).</summary>
    [Required]
    public int MonthCount { get; set; }

    /// <summary>False when the caller lacks ViewRates tenant-wide: every money field is then null.</summary>
    [Required]
    public bool CanViewMoney { get; set; }

    /// <summary>The one currency of all spend in the months; null when none was entered or two currencies were mixed.</summary>
    public string? Currency { get; set; }

    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>All applications of the cohort, suppressed sources included.</summary>
    [Required]
    public int ApplicationCount { get; set; }

    /// <summary>All spend entered in the months (also for sources without applications); null without ViewRates, with none entered, or with mixed currencies.</summary>
    public decimal? TotalSpend { get; set; }

    /// <summary>The gross profit of the rows that are shown (suppressed sources add nothing); null without ViewRates.</summary>
    public decimal? TotalGrossProfit { get; set; }

    /// <summary>Started assignments, in the rows that are shown, without rates (no gross profit could be worked out for them). 0 without ViewRates.</summary>
    [Required]
    public int StartsWithoutRates { get; set; }

    [Required]
    public List<SourceRoiRowModel> Rows { get; set; } = [];
}
