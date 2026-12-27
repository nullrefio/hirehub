namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>One row of the supply-vs-demand grid: a specialty. Supply counts people on the bench, demand counts open openings (one person fills one opening).</summary>
public class SupplyDemandRowModel : AbstractValidatableModel, IModel
{
    /// <summary>The specialty as the jobs spell it (the demand row's key), or, on a supply-only row, as the bench people spell it (case-merged, first spelling in ordinal order). "~none~" on the "No specialty" row. Otherwise the value to filter the candidate list by.</summary>
    [Required]
    public string Key { get; set; } = string.Empty;

    /// <summary>Display name: the specialty, or "No specialty".</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>True for the catch-all row of people (and jobs) with no specialty text. Always last.</summary>
    [Required]
    public bool IsUnspecified { get; set; }

    /// <summary>True when no open job has this specialty: the row exists only because of bench people. Placed after the rows that have demand.</summary>
    [Required]
    public bool IsSupplyOnly { get; set; }

    /// <summary>PEOPLE on the bench in this row (each once, however many specialties or licences map here). Null when withheld (1 to 4 people) or when the whole report is suppressed.</summary>
    public int? Supply { get; set; }

    [Required]
    public bool SupplyWithheld { get; set; }

    /// <summary>OPEN OPENINGS of open jobs in this row, all states (counts of openings, never withheld).</summary>
    [Required]
    public int Demand { get; set; }
}

/// <summary>One column of the supply-vs-demand grid: a US state, or the "Unknown state" column.</summary>
public class SupplyDemandColumnModel : AbstractValidatableModel, IModel
{
    /// <summary>The two-letter state code, or "unknown". Otherwise the value to pass as <c>benchState</c>.</summary>
    [Required]
    public string Key { get; set; } = string.Empty;

    /// <summary>Display name: the state code, or "Unknown state".</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>True for the catch-all column: jobs whose location has no US state, and bench people with no valid licence. Always last.</summary>
    [Required]
    public bool IsUnknown { get; set; }

    /// <summary>PEOPLE on the bench counted in this state (a valid licence and, when they named preferred states, a preference for it). Null when withheld or suppressed.</summary>
    public int? Supply { get; set; }

    [Required]
    public bool SupplyWithheld { get; set; }

    /// <summary>PEOPLE on the bench with a valid licence for this state, whatever their preferred states (the "Bench coverage" map). Null on the Unknown column, and when withheld or suppressed. The column may exist only for this number.</summary>
    public int? LicensedSupply { get; set; }

    [Required]
    public bool LicensedSupplyWithheld { get; set; }

    /// <summary>OPEN OPENINGS of open jobs in this state, all specialties.</summary>
    [Required]
    public int Demand { get; set; }
}

/// <summary>One non-empty cell of the grid (supply or demand above zero). A cell that is not listed is zero on both sides.</summary>
public class SupplyDemandCellModel : AbstractValidatableModel, IModel
{
    /// <summary><see cref="SupplyDemandRowModel.Key"/>.</summary>
    [Required]
    public string RowKey { get; set; } = string.Empty;

    /// <summary><see cref="SupplyDemandColumnModel.Key"/>.</summary>
    [Required]
    public string ColumnKey { get; set; } = string.Empty;

    /// <summary>PEOPLE on the bench in this cell. Null when withheld (1 to 4 people; zero is never withheld) or when the whole report is suppressed.</summary>
    public int? Supply { get; set; }

    [Required]
    public bool SupplyWithheld { get; set; }

    /// <summary>OPEN OPENINGS in this cell.</summary>
    [Required]
    public int Demand { get; set; }

    /// <summary>Open jobs in this cell.</summary>
    [Required]
    public int DemandJobs { get; set; }

    /// <summary>Supply minus demand: positive = people with no orders, negative = orders with nobody to send. Null when the supply is withheld.</summary>
    public int? Gap { get; set; }

    /// <summary>The gap divided by the larger of supply and demand, from -1 to 1, three decimals. Null when the supply is withheld.</summary>
    public decimal? GapRatio { get; set; }

    [Required]
    public SupplyDemandBandConstants Band { get; set; }
}

/// <summary>
/// <c>GET analytics/supply-demand</c> (Chunk 66a): "Where do we have clinicians with no orders, and orders with no clinicians?" A snapshot of now. Supply is PEOPLE on the bench (a person is the wallet owner, keyed by email) who are free to start inside
/// the next <see cref="HorizonDays"/> days; demand is OPEN OPENINGS of open jobs (the Demand report's numbers). One person fills one opening. A supply figure of 1 to 4 people is withheld (zero never is); a bench of fewer than
/// <see cref="MinimumSampleSize"/> people withholds every supply figure. Demand is never withheld.
/// </summary>
public class SupplyDemandReportModel : AbstractValidatableModel, IModel
{
    /// <summary>Always Snapshot.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    /// <summary>The day the report was worked out for (UTC).</summary>
    [Required]
    public DateOnly AsOf { get; set; }

    /// <summary>The horizon that was applied, 1 to 180 days.</summary>
    [Required]
    public int HorizonDays { get; set; }

    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>True when the bench has fewer than <see cref="MinimumSampleSize"/> people (and at least one): every supply figure is withheld and only demand shows.</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    /// <summary>PEOPLE on the bench in total (also those outside their preferred states, who are not in the grid). Null when suppressed.</summary>
    public int? BenchCount { get; set; }

    /// <summary>OPEN OPENINGS in the whole grid.</summary>
    [Required]
    public int OpenOpeningCount { get; set; }

    /// <summary>People left out because their availability was confirmed 30 or more days ago.</summary>
    [Required]
    public int StaleExcludedCount { get; set; }

    /// <summary>People left out because assignments cover every free day of their windows inside the horizon.</summary>
    [Required]
    public int BusyExcludedCount { get; set; }

    /// <summary>Bench people with valid licences but none in a preferred state: not in the grid, never guessed. Zero when suppressed.</summary>
    [Required]
    public int OutsidePreferenceCount { get; set; }

    /// <summary>The staleness rule, so the page never hard-codes it (30).</summary>
    [Required]
    public int AvailabilityStaleAfterDays { get; set; }

    /// <summary>Rows with demand first, then supply-only rows, most people plus openings first, then by name; "No specialty" last.</summary>
    [Required]
    public List<SupplyDemandRowModel> Rows { get; set; } = [];

    /// <summary>Same order; "Unknown state" last. A column may exist only for <see cref="SupplyDemandColumnModel.LicensedSupply"/>, with no supply and no demand.</summary>
    [Required]
    public List<SupplyDemandColumnModel> Columns { get; set; } = [];

    /// <summary>Only the cells with supply or demand above zero.</summary>
    [Required]
    public List<SupplyDemandCellModel> Cells { get; set; } = [];
}
