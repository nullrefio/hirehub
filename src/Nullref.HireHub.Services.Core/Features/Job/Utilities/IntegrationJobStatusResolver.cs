namespace Nullref.HireHub.Services.Core.Features.Job.Utilities;

/// <summary>
/// Reads back the <see cref="IntegrationJobStatusConstants"/> of a job from its lifecycle events (Chunk 46c). Status is
/// not a column: it is the LAST of the status events (Opened, Reopened, OnHold, Closed, Filled, Cancelled) recorded for
/// the job, and a job with none of them is Open (a job is created open; Created and Approved are not status events, and
/// neither is Posted). Newest by OccurredAt, then by CreatedTimestamp. Used by the integration services for the response
/// models and for the "only when it differs from the current state" rule.
/// </summary>
public static class IntegrationJobStatusResolver
{
    public static readonly JobEventTypeConstants[] StatusEventTypes =
    [
        JobEventTypeConstants.Opened,
        JobEventTypeConstants.Reopened,
        JobEventTypeConstants.OnHold,
        JobEventTypeConstants.Closed,
        JobEventTypeConstants.Filled,
        JobEventTypeConstants.Cancelled,
    ];

    public static IntegrationJobStatusConstants FromEvent(JobEventTypeConstants? eventType) => eventType switch
    {
        JobEventTypeConstants.OnHold => IntegrationJobStatusConstants.OnHold,
        JobEventTypeConstants.Closed => IntegrationJobStatusConstants.Closed,
        JobEventTypeConstants.Filled => IntegrationJobStatusConstants.Filled,
        JobEventTypeConstants.Cancelled => IntegrationJobStatusConstants.Cancelled,
        _ => IntegrationJobStatusConstants.Open,
    };

    /// <summary>The status of each given job (every id is present in the result).</summary>
    public static async Task<Dictionary<Guid, IntegrationJobStatusConstants>> Load(
        TenantDataContext.TenantDataContext context, IReadOnlyCollection<Guid> jobIds)
    {
        var result = jobIds.Distinct().ToDictionary(x => x, _ => IntegrationJobStatusConstants.Open);
        if (result.Count == 0)
            return result;

        var ids = result.Keys.ToList();
        var events = await context.JobEvent.AsNoTracking()
            .Where(x => ids.Contains(x.JobId) && StatusEventTypes.Contains(x.EventType))
            .Select(x => new { x.JobId, x.EventType, x.OccurredAt, x.CreatedTimestamp })
            .ToListAsync();

        foreach (var group in events.GroupBy(x => x.JobId))
        {
            var latest = group.OrderByDescending(x => x.OccurredAt).ThenByDescending(x => x.CreatedTimestamp).First();
            result[group.Key] = FromEvent(latest.EventType);
        }

        return result;
    }

    public static async Task<IntegrationJobStatusConstants> Load(TenantDataContext.TenantDataContext context, Guid jobId)
        => (await Load(context, [jobId]))[jobId];
}
