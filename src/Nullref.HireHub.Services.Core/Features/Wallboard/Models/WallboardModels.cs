using Nullref.HireHub.Services.Core.Features.Queue.Models;

namespace Nullref.HireHub.Services.Core.Features.Wallboard.Models;

/// <summary>Everything the TV wallboard shows (Chunk 63e, AGENCY-WORKFLOW-PLAN.md): the agency's week so far in counts. Response-only. No rate, spread, percentage or demographic field is ever returned, and a candidate's name only when
/// <see cref="ShowsNames"/> is true.</summary>
public class WallboardModel : IModel
{
    [Required]
    public DateTime GeneratedAt { get; set; }

    /// <summary>The caller's local date (in the zone they sent).</summary>
    [Required]
    public DateOnly Today { get; set; }

    /// <summary>The Monday the counted week started on.</summary>
    [Required]
    public DateOnly WeekStartsOn { get; set; }

    /// <summary>True only when the company allows names on the wallboard (<c>Company.WallboardShowsNames</c>) AND the caller may read candidates. The lists below carry no candidate name when false.</summary>
    [Required]
    public bool ShowsNames { get; set; }

    /// <summary>This week's totals, one per desk number, in display order (Submittals, Interviews, Offers, Starts).</summary>
    [Required]
    public List<WallboardTotalModel> Totals { get; set; } = [];

    /// <summary>Applications sent to the client since local midnight.</summary>
    [Required]
    public int SubmittalsToday { get; set; }

    /// <summary>Recruiters ranked by this week's starts, then submittals (the top <see cref="WallboardService.LeaderboardSize"/>).</summary>
    [Required]
    public List<WallboardLeaderModel> Leaderboard { get; set; } = [];

    /// <summary>This week's starts, newest first, at most <see cref="WallboardService.ListSize"/>; the count above them is exact.</summary>
    [Required]
    public List<WallboardEventModel> Starts { get; set; } = [];

    /// <summary>Today's submittals, newest first, at most <see cref="WallboardService.ListSize"/>.</summary>
    [Required]
    public List<WallboardEventModel> Submittals { get; set; } = [];

    /// <summary>The agency-wide work queue counts the caller's permissions let them see.</summary>
    [Required]
    public List<QueueCountModel> Queues { get; set; } = [];

    /// <summary>Where the agency's clinicians are working today (Chunk 68d): counts and facility names only, for staff and kiosk alike.</summary>
    [Required]
    public WallboardPlacementMapModel PlacementMap { get; set; } = new();
}

public class WallboardTotalModel : IModel
{
    [Required]
    public DeskMetricConstants Metric { get; set; }

    [Required]
    public int ThisWeek { get; set; }
}

public class WallboardLeaderModel : IModel
{
    /// <summary>1 for the leader; people with the same starts and submittals share a rank.</summary>
    [Required]
    public int Rank { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public int Submittals { get; set; }

    [Required]
    public int Interviews { get; set; }

    [Required]
    public int Offers { get; set; }

    [Required]
    public int Starts { get; set; }
}

public class WallboardEventModel : IModel
{
    [Required]
    public DateTime At { get; set; }

    /// <summary>"Maria S." (first name and last initial). Null unless the wallboard may show names.</summary>
    public string? CandidateName { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    /// <summary>The recruiter the application is credited to (assigned recruiter, otherwise the job's); null when nobody is.</summary>
    public string? RecruiterName { get; set; }
}

/// <summary>Counts and facility names only. No candidate name, no home location, no arc and no money field exists on this type (Chunk 68d, kiosk rule; a reflection test keeps it so). Response-only.</summary>
public class WallboardPlacementMapModel : IModel
{
    /// <summary>Clinicians (distinct people) on assignment today.</summary>
    [Required]
    public int TotalHeads { get; set; }

    [Required]
    public int TotalOpenOpenings { get; set; }

    /// <summary>Rows with no point to draw (a facility without a usable ZIP, and the "No facility recorded" row).</summary>
    [Required]
    public int UnmappedFacilityCount { get; set; }

    /// <summary>Most clinicians first, then most open orders, then name.</summary>
    [Required]
    public List<WallboardPlacementFacilityModel> Facilities { get; set; } = [];
}

public class WallboardPlacementFacilityModel : IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;

    public string? State { get; set; }

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    [Required]
    public int HeadsNow { get; set; }

    [Required]
    public PlacementEndingBandConstants EndingBand { get; set; }

    [Required]
    public int OpenOpenings { get; set; }
}
