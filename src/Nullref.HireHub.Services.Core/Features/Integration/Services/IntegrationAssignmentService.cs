using System.Linq.Expressions;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Utilities;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

namespace Nullref.HireHub.Services.Core.Features.Integration.Services;

public interface IIntegrationAssignmentService
{
    /// <summary>The placements of THIS client's applications as a change feed, oldest change first. Read-only; never carries rates, facility or shift.</summary>
    [QueryMethod]
    Task<IntegrationFeedModel<IntegrationAssignmentModel>> List(ListIntegrationAssignmentsModel query);
}

/// <summary>
/// The assignment record (Chunk 54a) as an integration client may see it: only the placements of applications the client submitted itself (the ticket carries the client's id AND the client's own application
/// reference, the same rule as <see cref="IntegrationApplicationService"/>), so another client's placement, and any a recruiter or the career site created, never appears. The caller is ALWAYS
/// <see cref="IIntegrationClientContextService"/>. Rates, margin, facility, shift and reasons are not part of the model at all.
/// </summary>
[ScopedLifetime]
public class IntegrationAssignmentService(IServiceConfiguration serviceConfiguration, IIntegrationClientContextService clientContext)
    : ServiceBase(serviceConfiguration), IIntegrationAssignmentService
{
    public async Task<IntegrationFeedModel<IntegrationAssignmentModel>> List(ListIntegrationAssignmentsModel query)
    {
        var clientId = RequireClientId();
        query.Validate();

        var ownedTicketIds = TenantContext.Ticket.AsNoTracking()
            .Where(x => x.IntegrationClientId == clientId
                && TenantContext.ExternalReference.Any(r => r.IntegrationClientId == clientId
                    && r.EntityType == ExternalEntityTypeConstants.Application && r.LocalId == x.Id))
            .Select(x => x.Id);

        var assignments = TenantContext.Assignment.AsNoTracking().Where(x => ownedTicketIds.Contains(x.TicketId));

        var since = query.UpdatedSinceUtc;
        if (since.HasValue)
            assignments = assignments.Where(x => x.ModifiedTimestamp >= since.Value);

        if (query.Status.HasValue)
            assignments = assignments.Where(StatusIs(query.Status.Value, AssignmentRules.TodayUtc()));

        var total = await assignments.CountAsync();
        var page = await assignments
            .OrderBy(x => x.ModifiedTimestamp).ThenBy(x => x.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(x => new Row
            {
                TicketId = x.TicketId,
                CandidateId = x.CandidateId,
                JobId = x.JobId,
                StartDate = x.StartDate,
                EndDate = x.EndDate,
                Stored = x.Status,
                ExtensionCount = x.Extensions.Count,
                ModifiedTimestamp = x.ModifiedTimestamp,
            })
            .ToListAsync();

        var items = await Describe(clientId, page);

        return new IntegrationFeedModel<IntegrationAssignmentModel>
        {
            Items = items,
            Page = query.Page,
            PageSize = query.PageSize,
            TotalItems = total,
            HasMore = (long)query.Page * query.PageSize < total,
            NextUpdatedSince = items.Count > 0 ? items.Max(x => x.UpdatedAt) : since,
        };
    }

    /// <summary>The derived statuses as a filter the database can run: Scheduled, Active and Completed are the dates of an assignment nobody ended early or cancelled.</summary>
    private static Expression<Func<TenantDataContext.Entity.Assignment, bool>> StatusIs(AssignmentStatusConstants status, DateOnly today) => status switch
    {
        AssignmentStatusConstants.Scheduled => x => x.Status == null && x.StartDate > today,
        AssignmentStatusConstants.Active => x => x.Status == null && x.StartDate <= today && x.EndDate >= today,
        AssignmentStatusConstants.Completed => x => x.Status == null && x.EndDate < today,
        _ => x => x.Status == status,
    };

    private async Task<List<IntegrationAssignmentModel>> Describe(Guid clientId, List<Row> rows)
    {
        if (rows.Count == 0)
            return [];

        var ticketIds = rows.Select(x => x.TicketId).ToList();
        var candidateIds = rows.Select(x => x.CandidateId).Distinct().ToList();
        var jobIds = rows.Select(x => x.JobId).Distinct().ToList();

        var applicationIds = (await TenantContext.ExternalReference.AsNoTracking()
                .Where(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.Application && ticketIds.Contains(x.LocalId))
                .Select(x => new { x.LocalId, x.ExternalId })
                .ToListAsync())
            .ToDictionary(x => x.LocalId, x => x.ExternalId);

        // A person can hold several references of one client; the oldest is the stable choice (as in the application view).
        var candidateExternalIds = (await TenantContext.ExternalReference.AsNoTracking()
                .Where(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.Candidate && candidateIds.Contains(x.LocalId))
                .OrderBy(x => x.CreatedTimestamp).ThenBy(x => x.ExternalId)
                .Select(x => new { x.LocalId, x.ExternalId })
                .ToListAsync())
            .GroupBy(x => x.LocalId)
            .ToDictionary(g => g.Key, g => g.First().ExternalId);

        var jobExternalIds = (await TenantContext.Job.AsNoTracking()
                .Where(x => jobIds.Contains(x.Id) && x.IntegrationClientId == clientId)
                .Select(x => new { x.Id, x.ExternalId })
                .ToListAsync())
            .ToDictionary(x => x.Id, x => x.ExternalId);

        var today = AssignmentRules.TodayUtc();
        var items = new List<IntegrationAssignmentModel>(rows.Count);
        foreach (var row in rows)
        {
            // The application reference always exists for an owned ticket; skip defensively rather than describe something unnameable.
            if (!applicationIds.TryGetValue(row.TicketId, out var applicationExternalId))
                continue;

            items.Add(new IntegrationAssignmentModel
            {
                ApplicationExternalId = applicationExternalId,
                CandidateExternalId = candidateExternalIds.GetValueOrDefault(row.CandidateId),
                JobExternalId = jobExternalIds.GetValueOrDefault(row.JobId),
                Status = AssignmentRules.Derive(row.StartDate, row.EndDate, row.Stored, today),
                StartDate = row.StartDate,
                EndDate = row.EndDate,
                ExtensionCount = row.ExtensionCount,
                UpdatedAt = IntegrationTime.ToStoredPrecision(row.ModifiedTimestamp).AsUtc(),
            });
        }

        return items;
    }

    private Guid RequireClientId()
        => clientContext.HasClient
            ? clientContext.ClientId!.Value
            : throw new InvalidOperationException("No integration client is bound to this request.");

    private sealed class Row
    {
        public Guid TicketId { get; init; }
        public Guid CandidateId { get; init; }
        public Guid JobId { get; init; }
        public DateOnly StartDate { get; init; }
        public DateOnly EndDate { get; init; }
        public AssignmentStatusConstants? Stored { get; init; }
        public int ExtensionCount { get; init; }
        public DateTime ModifiedTimestamp { get; init; }
    }
}
