namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>The moment a job started waiting for a submittal: an approved opening's <c>OpenedAt</c>, or (for a job with no opened opening) the job's creation. <see cref="ClientId"/> is the client of the job's facility.</summary>
public readonly record struct SpeedAnchor(Guid JobId, Guid? ClientId, DateTime AnchorAt);

/// <summary>An anchor paired with the first submittal on any ticket of its job at or after the anchor; <see cref="FirstSubmittedAt"/> is null while nobody has submitted yet.</summary>
public readonly record struct SpeedSample(Guid JobId, Guid? ClientId, DateTime AnchorAt, DateTime? FirstSubmittedAt, Guid? FirstTicketId)
{
    /// <summary>Days from the anchor to the first submittal, one decimal; null while awaiting.</summary>
    public double? Days => FirstSubmittedAt is { } s ? Math.Round(RawDays(s), 1, MidpointRounding.AwayFromZero) : null;

    private double RawDays(DateTime submittedAt) => Math.Max(0d, (submittedAt - AnchorAt).TotalDays);

    /// <summary>The unrounded days (never negative), the value medians are taken over.</summary>
    public double? ExactDays => FirstSubmittedAt is { } s ? RawDays(s) : null;
}

/// <summary>
/// Speed to submit (Chunk 65a, Decision 6 / D7 / 11), pure so it is testable without a database. <b>Anchor</b>: each approved opening's <c>OpenedAt</c> (one sample per opening); a job with no opened opening contributes one sample from its Created event, else its
/// <c>CreatedTimestamp</c>. <b>Sample</b>: days from the anchor to the earliest <c>Submittal.SubmittedAt</c> on any ticket of the job at or after the anchor (an earlier submittal, e.g. from before a reopen, is ignored). An anchor with no such submittal
/// yet is "awaiting" and is counted apart, not in the median. A median of fewer than <see cref="AnalyticsSuppressionHelper.MinimumSampleSize"/> samples is withheld.
/// </summary>
public static class SpeedToSubmitRules
{
    /// <summary>For each anchor, the earliest submittal of the job at or after the anchor. <paramref name="submittalsByJob"/> is sorted ascending by time; <see cref="SpeedSample.FirstTicketId"/> is that submittal's ticket (the Team tab credits it to the recruiter then).</summary>
    public static List<SpeedSample> Pair(IEnumerable<SpeedAnchor> anchors, IReadOnlyDictionary<Guid, List<(DateTime At, Guid TicketId)>> submittalsByJob)
    {
        var samples = new List<SpeedSample>();
        foreach (var anchor in anchors)
        {
            DateTime? at = null;
            Guid? ticketId = null;
            if (submittalsByJob.TryGetValue(anchor.JobId, out var list))
            {
                foreach (var submittal in list)
                {
                    if (submittal.At >= anchor.AnchorAt)
                    {
                        at = submittal.At;
                        ticketId = submittal.TicketId;
                        break;
                    }
                }
            }

            samples.Add(new SpeedSample(anchor.JobId, anchor.ClientId, anchor.AnchorAt, at, ticketId));
        }

        return samples;
    }

    /// <summary>Median days over the samples that have a submittal (null below the minimum sample size), that count (N), and how many are still awaiting a first submittal. The median is taken over unrounded days and rounded to one decimal.</summary>
    public static (double? MedianDays, int Count, int Awaiting) Summarise(IEnumerable<SpeedSample> samples)
    {
        var days = new List<double>();
        var awaiting = 0;
        foreach (var sample in samples)
        {
            if (sample.ExactDays is { } d)
                days.Add(d);
            else
                awaiting++;
        }

        var median = days.Count >= AnalyticsSuppressionHelper.MinimumSampleSize && AnalyticsMath.Median(days) is { } m ? Math.Round(m, 1, MidpointRounding.AwayFromZero) : (double?)null;
        return (median, days.Count, awaiting);
    }
}
