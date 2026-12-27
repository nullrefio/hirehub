namespace Nullref.HireHub.Services.Core.Features.Geography.Models;

/// <summary>
/// Who lives near a job (Chunk 68c, the Summary dialog of the job list): the candidates whose home ZIP centre is within the chosen radius of the job's facility, nearest 25. Response-only. Needs tenant-wide ViewCandidates;
/// the only point exposed is the ZIP centre (never an address). Carries no money.
/// </summary>
public class NearbyCandidatesModel : IModel
{
    public string? FacilityName { get; set; }

    public double? FacilityLatitude { get; set; }

    public double? FacilityLongitude { get; set; }

    [Required]
    public NearbyOriginStatusConstants OriginStatus { get; set; }

    [Required]
    public int WithinMiles { get; set; }

    /// <summary>The company's local radius, null when off.</summary>
    public int? LocalRadiusMiles { get; set; }

    /// <summary>How many candidates live within <see cref="WithinMiles"/> (all of them, not just the 25 listed).</summary>
    [Required]
    public int TotalWithin { get; set; }

    /// <summary>Candidates of the tenant with no recognised home ZIP ("12 candidates have no ZIP"): they can never be found by distance.</summary>
    [Required]
    public int NoLocationCount { get; set; }

    /// <summary>The nearest 25, then by last and first name.</summary>
    [Required]
    public List<NearbyCandidateModel> Items { get; set; } = [];
}

/// <summary>One candidate living near a job (see <see cref="NearbyCandidatesModel"/>).</summary>
public class NearbyCandidateModel : IModel
{
    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    public string? HomeCity { get; set; }

    public string? HomeState { get; set; }

    /// <summary>Whole straight-line miles, ZIP centre to ZIP centre.</summary>
    [Required]
    public int Miles { get; set; }

    /// <summary>Within the company's local radius (false when the radius is off).</summary>
    [Required]
    public bool IsLocal { get; set; }

    /// <summary>The candidate already has a ticket on this job.</summary>
    [Required]
    public bool HasLiveApplication { get; set; }

    /// <summary>The home ZIP centre, for the small map only.</summary>
    [Required]
    public double Latitude { get; set; }

    [Required]
    public double Longitude { get; set; }
}
