using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>What <see cref="BookedGpQueries.Load"/> reads: the assignments of the horizon with their upside flag, and the 12-month extension counts.</summary>
public sealed record BookedGpData(List<BookedGpSource> Sources, int Ended, int Extended);

/// <summary>
/// The reads behind the booked-GP report and the My Desk tile (Chunk 64a), next to <see cref="SpreadQueries"/> which it reuses for the assignments themselves. Static over the tenant context so no service needs a new constructor parameter.
/// The caller must already have checked ViewRates before showing any money: this reads rates.
/// </summary>
public static class BookedGpQueries
{
    public static async Task<BookedGpData> Load(TenantDataContextType context, IQueryable<TenantEntity.Ticket> visibleTickets, DateOnly today, DateOnly horizonEnd)
    {
        var horizonStart = OpeningsFlowRules.MondayOf(today);
        var loaded = await SpreadQueries.Load(context, visibleTickets, horizonStart, horizonEnd);

        // Newest outcome per assignment (newest by creation time, then id), as the ending-soon list reads it.
        var newest = new Dictionary<Guid, RedeployOutcomeConstants>();
        foreach (var chunk in loaded.Where(x => x.Status == null && x.Assignment.End >= today && x.Assignment.End <= horizonEnd).Select(x => x.Assignment.Id).Chunk(1000))
        {
            var rows = await context.AssignmentRedeployOutcome.AsNoTracking()
                .Where(x => chunk.Contains(x.AssignmentId))
                .Select(x => new { x.AssignmentId, x.Outcome, x.CreatedTimestamp, x.Id })
                .ToListAsync();
            foreach (var group in rows.GroupBy(x => x.AssignmentId))
                newest[group.Key] = group.OrderByDescending(x => x.CreatedTimestamp).ThenByDescending(x => x.Id).First().Outcome;
        }

        var sources = loaded
            .Select(x => new BookedGpSource(x.Assignment, BookedGpRules.InUpsideBand(x.Assignment.End, x.Status, newest.TryGetValue(x.Assignment.Id, out var outcome) ? outcome : null, today, horizonEnd)))
            .ToList();

        // Ended in the last 12 months (not cancelled), on tickets the caller may see; extended = at least one AssignmentExtension. One implementation, shared with the client scorecard (Chunk 65a).
        var (endedCount, extendedCount) = ExtensionRateQueries.Count(await ExtensionRateQueries.Load(context, visibleTickets, today), null, allClients: true);

        return new BookedGpData(sources, endedCount, extendedCount);
    }
}
