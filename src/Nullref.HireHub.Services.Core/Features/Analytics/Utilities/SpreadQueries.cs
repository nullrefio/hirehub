using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>One assignment as the spread report reads it: the rate facts of <see cref="SpreadAssignment"/> plus where it is worked and who is credited. <see cref="Status"/> is the stored status (EndedEarly; never Cancelled here) for the booked-GP upside band (Chunk 64a). Never leaves the service.</summary>
public sealed record SpreadSource(
    SpreadAssignment Assignment,
    Guid JobId,
    string? FacilityText,
    Guid? FacilityId,
    string? FacilityName,
    Guid? ClientId,
    string? ClientName,
    Guid? JobRecruiterUserId,
    Guid? TicketAssigneeUserId,
    AssignmentStatusConstants? Status);

/// <summary>
/// The one query behind the spread report, the My Desk tile and nothing else (Chunk 62a): the assignments that ran in a range on a set of tickets the caller may see, with their extension rate changes. Static over the tenant context, like
/// <c>SubmittalQueries</c>, so no service needs a new constructor parameter. A cancelled assignment never ran and is left out. The caller must already have checked ViewRates: this reads rates.
/// </summary>
public static class SpreadQueries
{
    public static async Task<List<SpreadSource>> Load(TenantDataContextType context, IQueryable<TenantEntity.Ticket> visibleTickets, DateOnly from, DateOnly to)
    {
        var rows = await context.Assignment.AsNoTracking()
            // The SQL form of AssignmentRules.CountsOn (Chunk 67a): not cancelled, and the dates (the early end is already in EndDate) overlap the range.
            .Where(a => a.StartDate <= to && a.EndDate >= from && a.Status != AssignmentStatusConstants.Cancelled)
            .Join(visibleTickets, a => a.TicketId, t => t.Id, (a, t) => new
            {
                a.Id,
                a.StartDate,
                a.EndDate,
                a.PayRate,
                a.BillRate,
                a.RatePeriod,
                a.GuaranteedHoursPerWeek,
                a.JobId,
                a.Facility,
                a.FacilityId,
                FacilityName = a.FacilityId != null ? a.ClientFacility!.Name : null,
                ClientId = a.FacilityId != null ? a.ClientFacility!.ClientId : (Guid?)null,
                ClientName = a.FacilityId != null ? a.ClientFacility!.Client!.Name : null,
                JobRecruiterUserId = t.Job!.RecruiterUserId,
                TicketAssigneeUserId = t.AssignedToUserId,
                a.Status,
            })
            .ToListAsync();

        if (rows.Count == 0)
            return [];

        var changes = await LoadChanges(context, rows.Select(x => x.Id));

        return rows.Select(x => new SpreadSource(
                new SpreadAssignment(x.Id, x.StartDate, x.EndDate, x.PayRate, x.BillRate, x.RatePeriod, x.GuaranteedHoursPerWeek, changes.TryGetValue(x.Id, out var list) ? list : []),
                x.JobId,
                x.Facility,
                x.FacilityId,
                x.FacilityName,
                x.ClientId,
                x.ClientName,
                x.JobRecruiterUserId,
                x.TicketAssigneeUserId,
                x.Status))
            .ToList();
    }

    /// <summary>The rate changes recorded at extensions, per assignment id (Chunk 68d: shared with the placement map). Assignments with none are absent.</summary>
    public static async Task<Dictionary<Guid, List<SpreadRateChange>>> LoadChanges(TenantDataContextType context, IEnumerable<Guid> assignmentIds)
    {
        var changes = new Dictionary<Guid, List<SpreadRateChange>>();
        foreach (var chunk in assignmentIds.Chunk(1000))
        {
            var part = await context.AssignmentExtension.AsNoTracking()
                .Where(x => chunk.Contains(x.AssignmentId) && (x.NewPayRate != null || x.NewBillRate != null || x.PreviousPayRate != null || x.PreviousBillRate != null))
                .Select(x => new { x.AssignmentId, x.PreviousEndDate, x.PreviousPayRate, x.PreviousBillRate, x.NewPayRate, x.NewBillRate })
                .ToListAsync();
            foreach (var change in part)
            {
                if (!changes.TryGetValue(change.AssignmentId, out var list))
                    changes[change.AssignmentId] = list = [];
                list.Add(new SpreadRateChange(change.PreviousEndDate.AddDays(1), change.PreviousPayRate, change.PreviousBillRate, change.NewPayRate, change.NewBillRate));
            }
        }

        return changes;
    }

    /// <summary>The group a source belongs to for the client and facility groupings (constant over the assignment's days).</summary>
    public static SpreadGroup ClientGroup(SpreadSource source)
        => source.ClientId is { } id ? new SpreadGroup(id.ToString(), source.ClientName ?? "Unnamed client", false) : new SpreadGroup(string.Empty, "No client", true);

    public static SpreadGroup FacilityGroup(SpreadSource source)
    {
        if (source.FacilityId is { } id)
            return new SpreadGroup(id.ToString(), string.IsNullOrWhiteSpace(source.ClientName) ? source.FacilityName ?? "Unnamed facility" : $"{source.FacilityName} ({source.ClientName})", false);

        // Free text from before facility records: group by the text so identical names still add up.
        var text = source.FacilityText?.Trim();
        return string.IsNullOrEmpty(text) ? new SpreadGroup(string.Empty, "No facility", true) : new SpreadGroup("text:" + text.ToLowerInvariant(), text, false);
    }
}
