namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>
/// Chunk 68d (DATA-INSIGHTS-CHUNK68-SPEC.md section 7): where the agency's clinicians are working today, one row per facility, with open orders. Heads and open orders are operational counts and are always shown; gross profit
/// per week is null for a caller without ViewRates (<see cref="CanViewRates"/> false; a 200, not a 403) and per facility when it has fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> assignments.
/// </summary>
public class PlacementMapReportModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateTime GeneratedAt { get; set; }

    /// <summary>The UTC day the map describes.</summary>
    [Required]
    public DateOnly Today { get; set; }

    [Required]
    public bool CanViewRates { get; set; }

    /// <summary>Clinicians (distinct people) on assignment today.</summary>
    [Required]
    public int TotalHeads { get; set; }

    [Required]
    public int TotalOpenOpenings { get; set; }

    /// <summary>The GP of the next seven days for everyone on the map; null without ViewRates or when the whole map has fewer than the minimum sample size of assignments.</summary>
    public decimal? TotalGrossProfitPerWeek { get; set; }

    /// <summary>Rows with no coordinates (a facility without a usable ZIP, and the "No facility recorded" row).</summary>
    [Required]
    public int UnmappedFacilityCount { get; set; }

    /// <summary>Most clinicians first, then most open orders, then name; the "No facility recorded" row is last.</summary>
    [Required]
    public List<PlacementMapFacilityModel> Facilities { get; set; } = [];

    /// <summary>Null unless <c>includeFlows</c> was asked for.</summary>
    public PlacementFlowsModel? Flows { get; set; }
}

public class PlacementMapFacilityModel : AbstractValidatableModel, IModel
{
    /// <summary>Null on the "No facility recorded" row.</summary>
    public Guid? FacilityId { get; set; }

    public Guid? ClientId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    public string? ClientName { get; set; }

    public string? State { get; set; }

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    /// <summary>Distinct clinicians on assignment here today.</summary>
    [Required]
    public int HeadsNow { get; set; }

    /// <summary>The soonest last day among the assignments here today; null when nobody is on assignment.</summary>
    public DateOnly? SoonestEndDate { get; set; }

    [Required]
    public PlacementEndingBandConstants EndingBand { get; set; }

    [Required]
    public int OpenOpenings { get; set; }

    /// <summary>Null without ViewRates, and when <see cref="GrossProfitSuppressed"/>.</summary>
    public decimal? GrossProfitPerWeek { get; set; }

    /// <summary>True when the caller may see money but the facility has fewer assignments than the minimum sample size.</summary>
    [Required]
    public bool GrossProfitSuppressed { get; set; }
}

/// <summary>Where clinicians come from (home state to the state they work in). Aggregates only: an arc is drawn from at least the minimum sample size of clinicians, smaller flows are counted, never listed.</summary>
public class PlacementFlowsModel : AbstractValidatableModel, IModel
{
    /// <summary>True when at least 60% of clinicians on assignment today have a home state.</summary>
    [Required]
    public bool Available { get; set; }

    /// <summary>0 to 1, three decimal places.</summary>
    [Required]
    public decimal HomeStateCoverage { get; set; }

    /// <summary>"Only 41% of clinicians on assignment have a home state (60% needed)."; null when <see cref="Available"/>.</summary>
    public string? UnavailableReason { get; set; }

    [Required]
    public List<PlacementFlowArcModel> Arcs { get; set; } = [];

    /// <summary>Clinicians working in their own home state (a number, not an arc).</summary>
    [Required]
    public int SameStateCount { get; set; }

    /// <summary>Home-state to work-state pairs with fewer clinicians than the minimum sample size (not drawn).</summary>
    [Required]
    public int WithheldArcCount { get; set; }
}

public class PlacementFlowArcModel : AbstractValidatableModel, IModel
{
    [Required]
    public string FromState { get; set; } = string.Empty;

    [Required]
    public string ToState { get; set; } = string.Empty;

    [Required]
    public int Count { get; set; }
}
