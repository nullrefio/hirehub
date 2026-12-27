using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>What <see cref="SpeedToSubmitQueries.Load"/> reads: the anchors (an opened opening, or a job with none) and, per job, the submittals at or after the earliest anchor, oldest first.</summary>
public sealed record SpeedToSubmitData(List<SpeedAnchor> Anchors, Dictionary<Guid, List<(DateTime At, Guid TicketId)>> SubmittalsByJob)
{
    /// <summary>The anchors paired with their first submittal (<see cref="SpeedToSubmitRules.Pair"/>).</summary>
    public List<SpeedSample> Samples() => SpeedToSubmitRules.Pair(Anchors, SubmittalsByJob);
}

/// <summary>
/// The reads behind speed to submit (Chunk 65a): a fixed handful of queries (anchors from openings, jobs with no opened opening, the Created events of those jobs, then the submittals of the anchored jobs in chunks of 1000 ids, like <see cref="SpreadQueries"/>).
/// Static over the tenant context so no service needs a new constructor parameter. The caller passes the openings and jobs it may see (confidential-job rule already applied).
/// </summary>
public static class SpeedToSubmitQueries
{
    public static async Task<SpeedToSubmitData> Load(
        TenantDataContextType context, IQueryable<TenantEntity.Opening> visibleOpenings, IQueryable<TenantEntity.Job> visibleJobs, DateOnly from, DateOnly to)
    {
        var rangeStart = DateTime.SpecifyKind(from.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
        var rangeEnd = DateTime.SpecifyKind(to.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
        var anchors = new List<SpeedAnchor>();

        var openings = await visibleOpenings
            .Where(x => x.OpenedAt >= rangeStart && x.OpenedAt < rangeEnd)
            .Select(x => new { x.JobId, x.OpenedAt, ClientId = x.Job!.FacilityId != null ? x.Job.ClientFacility!.ClientId : (Guid?)null })
            .ToListAsync();
        anchors.AddRange(openings.Select(x => new SpeedAnchor(x.JobId, x.ClientId, x.OpenedAt!.Value)));

        // Jobs with no opened opening: created in the range by their Created event, else (no event) by CreatedTimestamp.
        var created = JobEventTypeConstants.Created;
        var noOpening = await visibleJobs
            .Where(j => !context.Opening.Any(o => o.JobId == j.Id && o.OpenedAt != null))
            .Where(j => context.JobEvent.Any(e => e.JobId == j.Id && e.EventType == created && e.OccurredAt >= rangeStart && e.OccurredAt < rangeEnd)
                || (!context.JobEvent.Any(e => e.JobId == j.Id && e.EventType == created) && j.CreatedTimestamp >= rangeStart && j.CreatedTimestamp < rangeEnd))
            .Select(j => new
            {
                j.Id,
                ClientId = j.FacilityId != null ? j.ClientFacility!.ClientId : (Guid?)null,
                CreatedEventAt = context.JobEvent.Where(e => e.JobId == j.Id && e.EventType == created).Min(e => (DateTime?)e.OccurredAt),
                j.CreatedTimestamp,
            })
            .ToListAsync();
        foreach (var job in noOpening)
        {
            var at = job.CreatedEventAt ?? job.CreatedTimestamp;
            if (at >= rangeStart && at < rangeEnd)
                anchors.Add(new SpeedAnchor(job.Id, job.ClientId, DateTime.SpecifyKind(at, DateTimeKind.Utc)));
        }

        var byJob = new Dictionary<Guid, List<(DateTime At, Guid TicketId)>>();
        if (anchors.Count == 0)
            return new SpeedToSubmitData(anchors, byJob);

        var earliest = anchors.Min(x => x.AnchorAt);
        foreach (var chunk in anchors.Select(x => x.JobId).Distinct().Chunk(1000))
        {
            var rows = await context.Submittal.AsNoTracking()
                .Where(s => chunk.Contains(s.Ticket!.JobId) && s.SubmittedAt >= earliest)
                .Select(s => new { s.Ticket!.JobId, s.SubmittedAt, s.TicketId })
                .ToListAsync();
            foreach (var row in rows)
            {
                if (!byJob.TryGetValue(row.JobId, out var list))
                    byJob[row.JobId] = list = [];
                list.Add((DateTime.SpecifyKind(row.SubmittedAt, DateTimeKind.Utc), row.TicketId));
            }
        }

        foreach (var list in byJob.Values)
            list.Sort((a, b) => a.At.CompareTo(b.At));

        return new SpeedToSubmitData(anchors, byJob);
    }
}
