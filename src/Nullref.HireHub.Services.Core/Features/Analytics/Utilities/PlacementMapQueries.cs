using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>One assignment on today, as the placement map reads it. <see cref="HomeState"/> is only filled when flows are wanted and <see cref="Rates"/> only when the caller may see money. Never leaves the service.</summary>
public sealed record PlacementAssignmentRow(Guid AssignmentId, Guid CandidateId, Guid? FacilityId, DateOnly EndDate, string? HomeState, SpreadAssignment? Rates);

/// <summary>One open opening and the facility of its job.</summary>
public sealed record PlacementOpeningRow(Guid JobId, Guid? FacilityId);

/// <summary>A facility referenced by an assignment or an open opening.</summary>
public sealed record PlacementFacilityRow(Guid Id, string Name, Guid ClientId, string? ClientName, string? State, double? Latitude, double? Longitude, string? PostalCode);

/// <summary>Projected rows only (Chunk 68d); no entity leaves the queries.</summary>
public sealed record PlacementMapSource(IReadOnlyList<PlacementAssignmentRow> Assignments, IReadOnlyList<PlacementOpeningRow> Openings, IReadOnlyList<PlacementFacilityRow> Facilities);

/// <summary>
/// The reads behind the placement map (Chunk 68d), static over the tenant context like <see cref="SpreadQueries"/>. The caller passes the assignments and openings it may see (the confidential-job rule is the caller's), so the Owner tab, the staff wallboard and the kiosk
/// share one body. Three reads (assignments, openings, facilities) plus one for the rate changes when money is wanted.
/// </summary>
public static class PlacementMapQueries
{
    public static async Task<PlacementMapSource> Load(
        TenantDataContextType context, IQueryable<TenantEntity.Assignment> assignments, IQueryable<TenantEntity.Opening> openings, DateOnly today, bool withRates = false, bool withHomeState = false)
    {
        // The SQL form of AssignmentRules.Derive(...) == Active: started, not ended, and not stored as EndedEarly or Cancelled; confirmed below with Derive.
        var assignmentRows = await assignments
            .Where(a => a.StartDate <= today && a.EndDate >= today && a.Status != AssignmentStatusConstants.Cancelled && a.Status != AssignmentStatusConstants.EndedEarly)
            .Select(a => new
            {
                a.Id,
                a.CandidateId,
                a.FacilityId,
                a.StartDate,
                a.EndDate,
                a.Status,
                HomeState = a.Candidate!.HomeState,
                a.PayRate,
                a.BillRate,
                a.RatePeriod,
                a.GuaranteedHoursPerWeek,
            })
            .ToListAsync();
        assignmentRows = assignmentRows.Where(a => AssignmentRules.Derive(a.StartDate, a.EndDate, a.Status, today) == AssignmentStatusConstants.Active).ToList();

        var changes = withRates && assignmentRows.Count > 0
            ? await SpreadQueries.LoadChanges(context, assignmentRows.Select(x => x.Id))
            : [];

        var assignmentList = assignmentRows
            .Select(a => new PlacementAssignmentRow(
                a.Id,
                a.CandidateId,
                a.FacilityId,
                a.EndDate,
                withHomeState ? a.HomeState : null,
                withRates ? new SpreadAssignment(a.Id, a.StartDate, a.EndDate, a.PayRate, a.BillRate, a.RatePeriod, a.GuaranteedHoursPerWeek, changes.TryGetValue(a.Id, out var list) ? list : []) : null))
            .ToList();

        // Open openings of open jobs (the 55d predicate: opened, and not closed unless reopened after the close).
        var openingList = (await openings
                .Where(o => o.OpenedAt != null && (o.ClosedAt == null || o.ClosedAt < o.OpenedAt) && o.Job!.IsOpen)
                .Select(o => new { o.JobId, FacilityId = o.Job!.FacilityId })
                .ToListAsync())
            .Select(o => new PlacementOpeningRow(o.JobId, o.FacilityId))
            .ToList();

        var facilityIds = assignmentList.Select(x => x.FacilityId).Concat(openingList.Select(x => x.FacilityId)).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var facilities = new List<PlacementFacilityRow>();
        foreach (var chunk in facilityIds.Chunk(1000))
        {
            facilities.AddRange((await context.Facility.AsNoTracking()
                    .Where(f => chunk.Contains(f.Id))
                    .Select(f => new { f.Id, f.Name, f.ClientId, ClientName = f.Client!.Name, f.State, f.Latitude, f.Longitude, f.PostalCode })
                    .ToListAsync())
                .Select(f => new PlacementFacilityRow(f.Id, f.Name, f.ClientId, f.ClientName, f.State, f.Latitude, f.Longitude, f.PostalCode)));
        }

        return new PlacementMapSource(assignmentList, openingList, facilities);
    }
}
