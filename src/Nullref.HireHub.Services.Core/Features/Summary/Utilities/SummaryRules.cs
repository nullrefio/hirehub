using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Summary.Utilities;

/// <summary>Small pure rules of the client and job summaries (Chunk 57b), testable without a database.</summary>
public static class SummaryRules
{
    /// <summary>"Ending soon" look-ahead in days: the default of the 54c queue (<c>RedeploymentRules.DefaultDays</c>), so the card and the queue agree.</summary>
    public const int EndingSoonDays = 28;

    /// <summary>The most rows of the Jobs and Placements lists.</summary>
    public const int MaxListRows = 50;

    /// <summary>The live-candidate counts as donut segments: milestones in funnel order (<see cref="StageMilestoneOrder"/>), zeros are dropped.</summary>
    public static List<Models.SummaryStageCountModel> OrderByFunnel(IEnumerable<(StageMilestoneConstants Milestone, int Count)> counts)
        => counts.Where(x => x.Count > 0)
            .GroupBy(x => x.Milestone)
            .Select(g => new Models.SummaryStageCountModel { Milestone = g.Key, Count = g.Sum(x => x.Count) })
            .OrderBy(x => StageMilestoneOrder.Of(x.Milestone))
            .ToList();

    /// <summary>The later of two optional times.</summary>
    public static DateTime? Latest(DateTime? a, DateTime? b) => a is null ? b : b is null ? a : a > b ? a : b;
}
