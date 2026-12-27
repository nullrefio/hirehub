using Nullref.HireHub.Services.Core.Features.Analytics.Models;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>A stage a ticket has been in, with what the reach rule needs to know about it.</summary>
public readonly record struct ReachedStage(int Ordinal, StageKindConstants Kind, StageMilestoneConstants Milestone);

/// <summary>One ticket of the cohort, reduced to its source and the bucket it ended in.</summary>
public readonly record struct YieldTicket(string Key, string Name, Guid? IntegrationClientId, SourceYieldStageConstants Stage);

/// <summary>
/// The rules of the job-board yield report (Chunk 55c), pure so they are testable without a database.
///
/// <b>Reach.</b> The funnel's corrected rule (Chunk 36/37): a stage of kind Rejected or Withdrawn is a drop-out, not a rung, so it never counts towards "furthest stage reached" however high its ordinal sits. Every stage a ticket has had a
/// transition into counts (also the synthetic rows written for stages a move jumped over, as in the funnel: reaching stage N means N or later), plus its current stage, so a ticket with no recorded history is still placed. The furthest is
/// the reached stage with the highest pipeline ordinal; a Hired-kind stage anywhere in the reached set means Placed.
///
/// <b>The mapping onto the right-hand buckets.</b> Pipelines are tenant-defined, so the buckets are read off the furthest stage's milestone (the same mapping Chunk 55a used for
/// the desk): Hired is Placed; Offer is Offered; Interview and Onsite are Interviewed; Assessment or ClientSubmitted (Chunk 58a) is Submitted (for a pipeline without a Submitted-to-client stage, the first stage past screening, which in the healthcare pipeline is the credential check, when a recruiter would say a nurse is being put
/// forward); Screen is Screened. Sourced, Applied and Application review are "before screening": a ticket that ended up Rejected or Withdrawn there is Rejected early, one still in play is Awaiting screen. (Awaiting screen is an addition to the
/// plan's six buckets: without it every recent applicant would be miscounted as a rejection.) A ticket whose only stages were Rejected or Withdrawn is Rejected early. A ticket that was screened and then rejected stays Screened: the diagram says how far
/// people got, not why they stopped.
/// </summary>
public static class SourceYieldRules
{
    /// <summary>Longest range a request may ask for. Longer than the flow reports' 180 days: a board's yield needs time to show.</summary>
    public const int MaxRangeDays = 366;

    public const string ManualSourceName = "Manual (recruiter-added)";

    /// <summary>The buckets in display order.</summary>
    public static readonly SourceYieldStageConstants[] Stages =
    [
        SourceYieldStageConstants.RejectedEarly, SourceYieldStageConstants.AwaitingScreen, SourceYieldStageConstants.Screened, SourceYieldStageConstants.Submitted,
        SourceYieldStageConstants.Interviewed, SourceYieldStageConstants.Offered, SourceYieldStageConstants.Placed,
    ];

    public static string Label(SourceYieldStageConstants stage) => stage switch
    {
        SourceYieldStageConstants.RejectedEarly => "Rejected early",
        SourceYieldStageConstants.AwaitingScreen => "Awaiting screen",
        SourceYieldStageConstants.Screened => "Screened",
        SourceYieldStageConstants.Submitted => "Submitted",
        SourceYieldStageConstants.Interviewed => "Interviewed",
        SourceYieldStageConstants.Offered => "Offered",
        SourceYieldStageConstants.Placed => "Placed",
        _ => stage.ToString(),
    };

    public static string Description(SourceYieldStageConstants stage) => stage switch
    {
        SourceYieldStageConstants.RejectedEarly => "Rejected or withdrawn before being screened.",
        SourceYieldStageConstants.AwaitingScreen => "Applied and not yet screened; still in play.",
        SourceYieldStageConstants.Screened => "Furthest stage was a screen.",
        SourceYieldStageConstants.Submitted => "Furthest stage was a Submitted-to-client stage or, in a pipeline without one, the first stage past screening (assessment).",
        SourceYieldStageConstants.Interviewed => "Furthest stage was an interview or onsite.",
        SourceYieldStageConstants.Offered => "Furthest stage was an offer.",
        SourceYieldStageConstants.Placed => "Reached a hired stage.",
        _ => string.Empty,
    };

    /// <summary>A stage that counts towards reach: not a drop-out (Rejected or Withdrawn kind), and not the archive milestone (unless it is the hired stage).</summary>
    public static bool CountsTowardsReach(ReachedStage stage)
        => stage.Kind != StageKindConstants.Rejected
            && stage.Kind != StageKindConstants.Withdrawn
            && (stage.Milestone != StageMilestoneConstants.Archived || stage.Kind == StageKindConstants.Hired);

    /// <summary>The bucket a milestone belongs to. Milestones before screening map to Awaiting screen (the caller turns it into Rejected early when the ticket ended in a drop-out).</summary>
    public static SourceYieldStageConstants StageOf(StageMilestoneConstants milestone) => milestone switch
    {
        StageMilestoneConstants.Hired => SourceYieldStageConstants.Placed,
        StageMilestoneConstants.Offer => SourceYieldStageConstants.Offered,
        StageMilestoneConstants.Interview or StageMilestoneConstants.Onsite => SourceYieldStageConstants.Interviewed,
        StageMilestoneConstants.Assessment or StageMilestoneConstants.ClientSubmitted => SourceYieldStageConstants.Submitted,
        StageMilestoneConstants.Screen => SourceYieldStageConstants.Screened,
        _ => SourceYieldStageConstants.AwaitingScreen,
    };

    /// <summary>The bucket a ticket ended in, from every stage it reached and the kind of the stage it is in now.</summary>
    public static SourceYieldStageConstants Classify(IEnumerable<ReachedStage> reached, StageKindConstants currentKind)
    {
        var endedAsDropOut = currentKind is StageKindConstants.Rejected or StageKindConstants.Withdrawn;
        var forward = reached.Where(CountsTowardsReach).ToList();

        if (forward.Count == 0)
        {
            return endedAsDropOut ? SourceYieldStageConstants.RejectedEarly : SourceYieldStageConstants.AwaitingScreen;
        }

        if (forward.Any(x => x.Kind == StageKindConstants.Hired || x.Milestone == StageMilestoneConstants.Hired))
        {
            return SourceYieldStageConstants.Placed;
        }

        var furthest = forward.MaxBy(x => x.Ordinal);
        var bucket = StageOf(furthest.Milestone);
        return bucket == SourceYieldStageConstants.AwaitingScreen && endedAsDropOut ? SourceYieldStageConstants.RejectedEarly : bucket;
    }

    /// <summary>The source's display name: the integration client's name when the ticket came through one, else <c>Ticket.Source</c> trimmed, else the manual label.</summary>
    public static string SourceName(string? integrationClientName, string? ticketSource)
        => !string.IsNullOrWhiteSpace(integrationClientName) ? integrationClientName.Trim()
            : !string.IsNullOrWhiteSpace(ticketSource) ? ticketSource.Trim()
            : ManualSourceName;

    /// <summary>What tickets are grouped by: the client's id for an integration client (two clients with the same name stay apart, a renamed client stays one), otherwise the source text ignoring case.</summary>
    public static string SourceKey(Guid? integrationClientId, string name)
        => integrationClientId is { } id ? "client:" + id.ToString("N") : "source:" + name.ToLowerInvariant();

    /// <summary>The per-source rows: counts per bucket, placements and placement rate, with a source below <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> tickets reduced to its N.</summary>
    public static List<SourceYieldSourceModel> Summarise(IEnumerable<YieldTicket> tickets)
    {
        var rows = new List<SourceYieldSourceModel>();
        foreach (var group in tickets.GroupBy(x => x.Key))
        {
            var count = group.Count();
            var suppressed = count < AnalyticsSuppressionHelper.MinimumSampleSize;
            var first = group.First();
            var row = new SourceYieldSourceModel
            {
                // Case-insensitive groups can hold "Referral" and "referral": the same text is picked every run.
                Name = group.Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal).First(),
                IsIntegrationClient = first.IntegrationClientId != null,
                IntegrationClientId = first.IntegrationClientId,
                TicketCount = count,
                IsSuppressed = suppressed,
            };

            if (!suppressed)
            {
                row.StageCounts = Stages.Select(stage => group.Count(x => x.Stage == stage)).ToList();
                row.PlacedCount = group.Count(x => x.Stage == SourceYieldStageConstants.Placed);
                row.PlacementRate = AnalyticsSuppressionHelper.SuppressRate(count, (decimal)row.PlacedCount.Value / count);
            }

            rows.Add(row);
        }

        return rows.OrderByDescending(x => x.TicketCount).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
