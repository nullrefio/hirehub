namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>One facility cell inside a client block of the GP concentration treemap (Chunk 65b), or the "Other facilities" cell that gathers the facilities with fewer than the minimum sample of assignments.</summary>
public class GpConcentrationFacilityModel : AbstractValidatableModel, IModel
{
    /// <summary>The facility id as text, "text:..." for a free-text facility, or "other-facilities" on the folded cell. Unique inside its client.</summary>
    [Required]
    public string Key { get; set; } = string.Empty;

    /// <summary>Null on the folded cell and on free-text facilities.</summary>
    public Guid? FacilityId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>True on the "Other facilities" cell (it never names a facility).</summary>
    [Required]
    public bool IsOther { get; set; }

    /// <summary>N: assignments that earned GP in the range at this facility (all the folded facilities together on the Other cell).</summary>
    [Required]
    public int AssignmentCount { get; set; }

    /// <summary>The GP earned in the range (same estimate as the spread report), rounded to cents.</summary>
    [Required]
    public decimal Gp { get; set; }

    /// <summary>This cell's share of its client's GP, 0 to 1, three decimals.</summary>
    [Required]
    public decimal ShareOfClient { get; set; }
}

/// <summary>One client block of the GP concentration treemap (Chunk 65b), the "No client" block, or the "Other clients" block that gathers the clients with fewer than the minimum sample of assignments (its <see cref="Facilities"/> is empty, so a small client is never named).</summary>
public class GpConcentrationClientModel : AbstractValidatableModel, IModel
{
    /// <summary>The client id as text, empty on the No-client block, or "other-clients" on the folded block.</summary>
    [Required]
    public string Key { get; set; } = string.Empty;

    /// <summary>Null on the No-client and Other-clients blocks.</summary>
    public Guid? ClientId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>True for the block of assignments with no client on record.</summary>
    [Required]
    public bool IsUnassigned { get; set; }

    /// <summary>True on the "Other clients" block.</summary>
    [Required]
    public bool IsOther { get; set; }

    /// <summary>N: assignments that earned GP in the range for this client (all the folded clients together on the Other block).</summary>
    [Required]
    public int AssignmentCount { get; set; }

    /// <summary>The GP earned in the range, rounded to cents.</summary>
    [Required]
    public decimal Gp { get; set; }

    /// <summary>This block's share of the total GP, 0 to 1, three decimals.</summary>
    [Required]
    public decimal Share { get; set; }

    /// <summary>The facility cells, most GP first, the Other cell last. Empty on the Other-clients block.</summary>
    [Required]
    public List<GpConcentrationFacilityModel> Facilities { get; set; } = [];
}

/// <summary>
/// <c>GET analytics/gp-concentration</c> (Chunk 65b): "How much of my GP rests on one client?" The GP (same estimate as the spread report: guaranteed hours and the rates in force each day) of every assignment that ran in the range, per client and
/// then per facility. Its total equals the spread report's total for the same range. Needs ViewRates and ViewAnalytics. A client under the minimum sample size is folded into one Other-clients block, a facility into Other facilities, and a report with fewer assignments in all is reduced to its N (no blocks).
/// </summary>
public class GpConcentrationReportModel : AbstractValidatableModel, IModel
{
    /// <summary>Always Activity.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }

    /// <summary>The threshold in force.</summary>
    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>Assignments that earned GP in the range.</summary>
    [Required]
    public int AssignmentCount { get; set; }

    /// <summary>Assignments that ran in the range but have no usable rates; they are in no block and no total.</summary>
    [Required]
    public int AssignmentsWithoutRates { get; set; }

    /// <summary>True when fewer than the minimum sample of assignments earned GP: no blocks, no totals.</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    /// <summary>Equals the spread report's total spread for the same range. Null when suppressed.</summary>
    public decimal? TotalGp { get; set; }

    /// <summary>The share of the total held by the biggest named client (never the Other or No-client block), 0 to 1. Null when suppressed or when no client is named.</summary>
    public decimal? TopClientShare { get; set; }

    /// <summary>The name of that client.</summary>
    public string? TopClientName { get; set; }

    /// <summary>The share held by the three biggest named clients together, 0 to 1.</summary>
    public decimal? TopThreeShare { get; set; }

    /// <summary>Most GP first; the Other-clients block, then the No-client block last. Empty when suppressed.</summary>
    [Required]
    public List<GpConcentrationClientModel> Clients { get; set; } = [];
}
