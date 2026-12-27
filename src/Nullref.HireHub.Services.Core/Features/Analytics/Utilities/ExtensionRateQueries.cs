using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>An assignment that ended in the 12-month window of the extension rate (Chunk 64a): not Cancelled, <c>EndDate</c> in [today - <see cref="BookedGpRules.ExtensionLookbackDays"/>, today - 1]. <see cref="ClientId"/> is the client of the assignment's facility, null when it has none.</summary>
public readonly record struct EndedAssignment(Guid AssignmentId, Guid? ClientId, DateOnly EndDate, bool WasExtended);

/// <summary>
/// The ONE place that reads which assignments ended in the last 12 months and which of them were extended (Chunk 65a, Decision 9; extracted from <see cref="BookedGpQueries.Load"/> without changing its numbers).
/// The booked-GP report and the client scorecard both count through here and both turn the counts into a rate with <see cref="BookedGpRules.ExtensionRate"/>; there is no second definition.
/// </summary>
public static class ExtensionRateQueries
{
    /// <summary>One query: the assignments of the caller's visible tickets that ended in the window, each with its client and whether it has at least one extension.</summary>
    public static async Task<List<EndedAssignment>> Load(TenantDataContextType context, IQueryable<TenantEntity.Ticket> visibleTickets, DateOnly today)
    {
        var from = today.AddDays(-BookedGpRules.ExtensionLookbackDays);
        var to = today.AddDays(-1);
        var rows = await context.Assignment.AsNoTracking()
            .Where(a => a.Status != AssignmentStatusConstants.Cancelled && a.EndDate >= from && a.EndDate <= to)
            .Join(visibleTickets, a => a.TicketId, t => t.Id, (a, _) => new
            {
                a.Id,
                ClientId = a.FacilityId != null ? a.ClientFacility!.ClientId : (Guid?)null,
                a.EndDate,
                WasExtended = a.Extensions.Any(),
            })
            .ToListAsync();

        return rows.Select(x => new EndedAssignment(x.Id, x.ClientId, x.EndDate, x.WasExtended)).ToList();
    }

    /// <summary>(ended, extended) over all rows (<paramref name="allClients"/>), or over one client's rows; <paramref name="clientId"/> null with <paramref name="allClients"/> false counts the rows that have no client.</summary>
    public static (int Ended, int Extended) Count(IEnumerable<EndedAssignment> rows, Guid? clientId, bool allClients)
    {
        var ended = 0;
        var extended = 0;
        foreach (var row in rows)
        {
            if (!allClients && row.ClientId != clientId)
                continue;

            ended++;
            if (row.WasExtended)
                extended++;
        }

        return (ended, extended);
    }
}
