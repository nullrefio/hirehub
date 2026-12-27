namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>
/// One figure of a client scorecard (Chunk 65a): the client's value, how many records it rests on, and the same figure pooled over the whole agency beside it. A figure is withheld (Value null, <see cref="IsSuppressed"/> true, N kept) when fewer than
/// <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> records stand behind it; the money figures are null (N 0, not suppressed) when the caller lacks View Rates.
/// </summary>
public class ClientScorecardFigureModel : AbstractValidatableModel, IModel
{
    [Required]
    public ClientScorecardFigureConstants Figure { get; set; }

    /// <summary>Display name ("Client response time").</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>One sentence saying how the figure is counted.</summary>
    [Required]
    public string Description { get; set; } = string.Empty;

    /// <summary>True for GP per hour, Total GP and GP per start.</summary>
    [Required]
    public bool IsMoney { get; set; }

    /// <summary>False for client response time, speed to submit and submittals per start (a lower number is better).</summary>
    [Required]
    public bool HigherIsBetter { get; set; }

    /// <summary>Days (response time, speed to submit), a 0 to 1 share (conversion, fill and extension rates), a count (submittals per start) or money. Null when suppressed, when there is no data, or for money without View Rates.</summary>
    public decimal? Value { get; set; }

    /// <summary>N: the records the figure rests on (answered submittals, the cohort, closes, samples, ended assignments, rated assignments or submittals). Always filled; 0 for money without View Rates.</summary>
    [Required]
    public int SampleSize { get; set; }

    /// <summary>True when N is below the minimum sample size, so the value is withheld (the screen prints "&lt;5").</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    /// <summary>The same figure over all visible records, this client and the No-client row included (not an average of client figures). Null on the agency row itself.</summary>
    public decimal? AgencyValue { get; set; }

    [Required]
    public int AgencySampleSize { get; set; }

    /// <summary>Thirteen weekly points (oldest first), each the figure over the 28 days ending that week; null for a suppressed or empty point. Empty for figures without a trend and on the list endpoint.</summary>
    [Required]
    public List<decimal?> Trend { get; set; } = [];
}

/// <summary>One client's scorecard (or the Agency row, or the No-client row).</summary>
public class ClientScorecardModel : AbstractValidatableModel, IModel
{
    /// <summary>Null on the No-client row and on the Agency row.</summary>
    public Guid? ClientId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>True for the row of records that have no client (work whose job and assignment name no facility).</summary>
    [Required]
    public bool IsUnassigned { get; set; }

    [Required]
    public bool IsActive { get; set; }

    /// <summary>Submittal rows sent in the range.</summary>
    [Required]
    public int SubmittalCount { get; set; }

    /// <summary>Submittals sent in the range that are still Sent with no client response.</summary>
    [Required]
    public int UnansweredCount { get; set; }

    /// <summary>Tickets that first reached the Starts step in the range.</summary>
    [Required]
    public int StartCount { get; set; }

    /// <summary>Starts in the range on tickets that never had a submittal (direct placements); left out of submittals per start.</summary>
    [Required]
    public int StartsWithoutSubmittal { get; set; }

    /// <summary>Openings (or jobs without one) that came up in the range and have no submittal yet; left out of speed to submit.</summary>
    [Required]
    public int AwaitingFirstSubmittalCount { get; set; }

    /// <summary>Distinct clinicians on a live assignment today (not limited to the range).</summary>
    [Required]
    public int ActiveHeads { get; set; }

    /// <summary>All ten figures, in the order of <see cref="ClientScorecardFigureConstants"/>.</summary>
    [Required]
    public List<ClientScorecardFigureModel> Figures { get; set; } = [];
}

/// <summary><c>GET clients/{id}/scorecard</c> (Chunk 65a): one client's scorecard with the agency figure beside each and weekly trends.</summary>
public class ClientScorecardReportModel : AbstractValidatableModel, IModel
{
    /// <summary>Always Activity.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }

    /// <summary>First day of the window of the extension rate (today minus 365), whatever the range.</summary>
    [Required]
    public DateOnly ExtensionFrom { get; set; }

    /// <summary>Last day of the window of the extension rate (yesterday).</summary>
    [Required]
    public DateOnly ExtensionTo { get; set; }

    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>False when the caller lacks View Rates: the money figures are null.</summary>
    [Required]
    public bool CanViewRates { get; set; }

    /// <summary>The thirteen week-end dates the trends use, oldest first.</summary>
    [Required]
    public List<DateOnly> TrendWeekEnds { get; set; } = [];

    [Required]
    public ClientScorecardModel Client { get; set; } = new();
}

/// <summary><c>GET analytics/client-scorecards</c> (Chunk 65a): every client's scorecard and the agency row. No trends.</summary>
public class ClientScorecardListModel : AbstractValidatableModel, IModel
{
    /// <summary>Always Activity.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }

    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>False when the caller lacks View Rates: the money figures are null.</summary>
    [Required]
    public bool CanViewRates { get; set; }

    /// <summary>The whole agency ("Agency"); its figures carry no agency value.</summary>
    [Required]
    public ClientScorecardModel Agency { get; set; } = new();

    /// <summary>By name; an inactive client only when it has data in the range; the No-client row last, only when it has data.</summary>
    [Required]
    public List<ClientScorecardModel> Clients { get; set; } = [];
}
