using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

/// <summary>
/// The one query behind "clear to start" (Chunk 64b): the endpoint, the queue and the My Desk tile all call it, so they cannot disagree. Static over the tenant context, like <see cref="SpreadQueries"/>. It does no permission check
/// (the caller has established who may see the tickets and, for <c>includeMoney</c>, that they hold ViewRates). Readiness is <see cref="CredentialReadinessEngine"/> with the assignment's last day as <c>EndsOn</c>; the requirements are the
/// job's, its facility's and its client's (57c) as everywhere else. Rows come back soonest start first, then by candidate name; the caller applies any row cap.
/// </summary>
public static class ClearToStartQueries
{
    public static async Task<List<ClearToStartItemModel>> Load(TenantDataContextType context, IQueryable<TenantEntity.Ticket> tickets, DateOnly today, int days, bool includeMoney)
    {
        var windowEnd = today.AddDays(days);
        var rows = await context.Assignment.AsNoTracking()
            .Where(a => a.Status == null && a.StartDate > today && a.StartDate <= windowEnd)
            .Join(tickets, a => a.TicketId, t => t.Id, (a, t) => new
            {
                AssignmentId = a.Id,
                a.TicketId,
                a.CandidateId,
                FirstName = a.Candidate!.FirstName,
                LastName = a.Candidate!.LastName,
                Email = a.Candidate!.Email,
                a.JobId,
                JobTitle = t.Job!.Title,
                FacilityText = a.Facility,
                FacilityName = a.FacilityId != null ? a.ClientFacility!.Name : null,
                ClientName = a.FacilityId != null ? a.ClientFacility!.Client!.Name : null,
                a.StartDate,
                a.EndDate,
            })
            .ToListAsync();
        if (rows.Count == 0)
            return [];

        // The assignment id stands in for the ticket id in the readiness batch, so two assignments on one ticket are judged separately.
        var readiness = await CredentialReadinessEngine.ForTickets(
            context,
            rows.Select(x => new ReadinessTicket
            {
                TicketId = x.AssignmentId,
                JobId = x.JobId,
                CandidateEmail = x.Email,
                JobStartDate = x.StartDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                EndsOn = x.EndDate,
            }).ToList(),
            today);

        var items = rows
            .Where(x => readiness.TryGetValue(x.AssignmentId, out var r) && ClearToStartRules.IsNotClear(r.Required, r.Satisfied))
            .Select(x =>
            {
                var r = readiness[x.AssignmentId];
                var facility = string.IsNullOrWhiteSpace(x.FacilityName) ? x.FacilityText : x.FacilityName;
                return new ClearToStartItemModel
                {
                    AssignmentId = x.AssignmentId,
                    TicketId = x.TicketId,
                    CandidateId = x.CandidateId,
                    CandidateName = $"{x.FirstName} {x.LastName}".Trim(),
                    JobId = x.JobId,
                    JobTitle = x.JobTitle,
                    Facility = string.IsNullOrWhiteSpace(facility) ? null : facility,
                    ClientName = x.ClientName,
                    StartDate = x.StartDate,
                    EndDate = x.EndDate,
                    DaysToStart = x.StartDate.DayNumber - today.DayNumber,
                    Required = r.Required,
                    Satisfied = r.Satisfied,
                    Missing = r.Missing,
                };
            })
            .OrderBy(x => x.StartDate).ThenBy(x => x.CandidateName, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.AssignmentId)
            .ToList();

        if (includeMoney && items.Count > 0)
        {
            var ticketIds = items.Select(x => x.TicketId).Distinct().ToList();
            var sources = await SpreadQueries.Load(context, tickets.Where(t => ticketIds.Contains(t.Id)), items.Min(x => x.StartDate), items.Max(x => x.EndDate));
            var byAssignment = sources.ToDictionary(x => x.Assignment.Id, x => x.Assignment);
            foreach (var item in items)
            {
                if (!byAssignment.TryGetValue(item.AssignmentId, out var assignment))
                    continue;

                var (spread, usableDays) = SpreadRules.SpreadIn(assignment, assignment.Start, assignment.End);
                item.GpOverAssignment = usableDays > 0 ? spread : null;
            }
        }

        return items;
    }
}
