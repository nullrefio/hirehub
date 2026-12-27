namespace Nullref.HireHub.Services.Core.Features.Analytics.Models;

/// <summary>One bucket on the right-hand side of the job-board yield diagram, in display order.</summary>
public class SourceYieldStageModel : AbstractValidatableModel, IModel
{
    [Required]
    public SourceYieldStageConstants Stage { get; set; }

    /// <summary>Display name ("Rejected early", "Placed").</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>One sentence saying which milestones the bucket stands for.</summary>
    [Required]
    public string Description { get; set; } = string.Empty;
}

/// <summary>One application source (an integration client, the career site, referrals, manual) and where its tickets ended up.</summary>
public class SourceYieldSourceModel : AbstractValidatableModel, IModel
{
    /// <summary>The integration client's name, else <c>Ticket.Source</c> as typed (case-insensitively merged), else "Manual (recruiter-added)".</summary>
    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>True for a job board or other outside system that sent the tickets through the Integration API.</summary>
    [Required]
    public bool IsIntegrationClient { get; set; }

    public Guid? IntegrationClientId { get; set; }

    /// <summary>N: how many tickets of this source applied in the range. Always filled, also when the source is suppressed.</summary>
    [Required]
    public int TicketCount { get; set; }

    /// <summary>True when <see cref="TicketCount"/> is below the minimum sample size. Then only N is shown: no per-stage counts, no placements, no rate (52f rule).</summary>
    [Required]
    public bool IsSuppressed { get; set; }

    /// <summary>Tickets per right-hand bucket, in the order of <see cref="SourceYieldReportModel.Stages"/>; always as long as that list when present. Empty when the source is suppressed.</summary>
    [Required]
    public List<int> StageCounts { get; set; } = [];

    /// <summary>Tickets whose furthest stage is Placed. Null when suppressed.</summary>
    public int? PlacedCount { get; set; }

    /// <summary>Placed / tickets, 0 to 1. Null when suppressed.</summary>
    public decimal? PlacementRate { get; set; }
}

/// <summary>
/// <c>GET analytics/source-yield</c> (Chunk 55c): "Which job board sends people we actually place?" Tickets by source (integration client name, else <c>Ticket.Source</c>) against the furthest point they reached, by the
/// funnel's corrected reach rule (a rejected or withdrawn stage is not a rung of the funnel). A cohort report: tickets are grouped by the day they applied and followed to wherever they are now.
/// </summary>
public class SourceYieldReportModel : AbstractValidatableModel, IModel
{
    /// <summary>Always Cohort.</summary>
    [Required]
    public ReportTypeConstants ReportType { get; set; }

    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }

    /// <summary>The specialty filter that was applied, or null for all.</summary>
    public string? Specialty { get; set; }

    /// <summary>Every specialty of the (visible) jobs that have tickets, for the filter list. Job labels, not people, so they are never suppressed.</summary>
    [Required]
    public List<string> Specialties { get; set; } = [];

    /// <summary>N for the whole cohort: tickets that applied in the range, all sources, suppressed ones included.</summary>
    [Required]
    public int TicketCount { get; set; }

    /// <summary>Tickets of the sources that are drawn (not suppressed). The diagram's totals add up to this.</summary>
    [Required]
    public int ChartedTicketCount { get; set; }

    /// <summary>The threshold in force, so the UI can say "fewer than 5" without hard-coding it.</summary>
    [Required]
    public int MinimumSampleSize { get; set; }

    /// <summary>The right-hand buckets in display order.</summary>
    [Required]
    public List<SourceYieldStageModel> Stages { get; set; } = [];

    /// <summary>Largest source first, then by name.</summary>
    [Required]
    public List<SourceYieldSourceModel> Sources { get; set; } = [];
}
