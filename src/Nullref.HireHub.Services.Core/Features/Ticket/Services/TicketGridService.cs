using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Services;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.SavedView.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using Nullref.HireHub.Services.Core.Filtering;
using TicketEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity.Ticket;

namespace Nullref.HireHub.Services.Core.Features.Ticket.Services;

public interface ITicketGridService
{
    /// <summary>A page of the pipeline grid (Chunk 59a): the board's tickets as flattened rows (candidate, job, client, facility, stage, days in stage, assignee, readiness n/m, latest submittal, licence states, availability, custom fields, last activity), sorted and paged on the server.
    /// The tickets are the board's: the same visibility (job access and confidential jobs), the same "hide closed cards after N days" rule, the same saved view and client / facility scope; an unusable saved view is a 404. Authorization (ViewKanbanBoard) is enforced at the controller.</summary>
    [QueryMethod]
    Task<PaginatedResponseModel<TicketGridRowModel>> List(TicketGridQueryModel query);

    /// <summary>Chunk 60b: the grid rows of these tickets, in the order given, for the queues page. Each ticket must be one the caller may see (<see cref="TicketVisibility"/>): an id they may not see, or a deleted ticket, is simply left out. Unlike <see cref="List"/> there is no
    /// saved view, scope or "hide closed cards" rule, because a queue (ending soon on a hired clinician, for one) is not the board. Signals are the board's, so a closed ticket past the company's hide setting has none. Not an endpoint: <c>QueueService</c> calls it.</summary>
    Task<List<TicketGridRowModel>> RowsForTickets(IReadOnlyList<Guid> ticketIds, DateTime nowUtc);
}

/// <summary>
/// Chunk 59a (AGENCY-WORKFLOW-PLAN.md): the read side of the pipeline grid. It never reimplements the board: the ticket set is built from <see cref="TicketVisibility"/>, <c>ApplyAutoHide</c>, <see cref="SavedViewTicketFilter"/> and the scope filter, exactly as
/// <c>TicketService.ListBoard</c> does, and the readiness / submittal / stage-time / colour-rule columns are the board's own card signals for the page's tickets (<see cref="IBoardSignalsService"/>, one batch). Rates, documents, numbers and files never appear.
/// Candidate-level columns (availability, licence states) need ViewCandidates tenant-wide and are empty without it. Writes go through <c>TicketService</c> (fields) and <c>MoveStage</c> (stage), never through here.
/// </summary>
[ScopedLifetime]
public class TicketGridService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    ITicketFilterEvaluator filterEvaluator,
    IBoardSignalsService boardSignalsService)
    : ServiceBase(serviceConfiguration), ITicketGridService
{
    /// <summary>The most rows a page returns.</summary>
    public const int MaxPageSize = 200;

    /// <summary>"Now" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateTime NowUtc() => DateTime.UtcNow;

    public async Task<PaginatedResponseModel<TicketGridRowModel>> List(TicketGridQueryModel query)
    {
        query.Validate();

        var userId = UserContextService.UserId;
        var now = NowUtc();
        var pageSize = query.PageSize < 1 ? 25 : Math.Min(query.PageSize, MaxPageSize);
        var pageNumber = Math.Max(query.PageNumber, 1);

        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
        var tickets = TicketVisibility.ApplyAutoHide(visibility.Apply(TenantContext.Ticket.AsNoTracking()), await TicketVisibility.LoadHideClosedAfterDays(TenantContext), now);
        tickets = await SavedViewTicketFilter.Apply(filterEvaluator, TenantContext, userId, tickets, query.SavedViewId);
        tickets = await SavedViewTicketFilter.ApplyScope(filterEvaluator, TenantContext, tickets, query.ClientId, query.FacilityId);
        tickets = ApplyFilters(tickets, query, userId);

        // The signal-based chips need every remaining ticket's card signals before anything can be paged (same cost as loading the board).
        if (query.Chip is { } chip && TicketGridChipRules.NeedsSignals(chip))
        {
            var candidates = await tickets.Select(x => new { x.Id, x.AssignedToUserId }).ToListAsync();
            var all = candidates.Select(x => x.Id).ToList();
            var signals = all.Count == 0
                ? []
                : (await boardSignalsService.ListSignals(now, null, query.SavedViewId, query.ClientId, query.FacilityId, all)).Items.ToDictionary(x => x.TicketId);
            var kept = candidates
                .Where(x => signals.TryGetValue(x.Id, out var s) && TicketGridChipRules.Matches(chip, s, x.AssignedToUserId, userId))
                .Select(x => x.Id)
                .ToList();
            tickets = tickets.Where(x => kept.Contains(x.Id));
        }

        var total = await tickets.CountAsync();

        // Chunk 60a, "Due first": the due time is a date plus a per-stage number of days, so the order is worked out from three small columns and only the page's ids are read in full.
        List<Guid>? duePage = null;
        var parsedOrder = TicketGridColumns.ParseOrder(query.Order);
        if (total > 0 && parsedOrder.HasValue && parsedOrder.Value.Column == TicketGridColumns.Due)
        {
            var pageIds = await PageByDue(tickets, parsedOrder.Value.Descending, (pageNumber - 1) * pageSize, pageSize);
            duePage = pageIds;
            tickets = tickets.Where(x => pageIds.Contains(x.Id));
        }

        var rows = total == 0
            ? []
            : await ProjectRows(duePage != null ? tickets : ApplyOrder(tickets, query.Order)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize));

        if (duePage != null)
            rows = rows.OrderBy(x => duePage.IndexOf(x.TicketId)).ToList();

        var items = await BuildItems(rows, now, userId, query.ColorMode, query.SavedViewId, query.ClientId, query.FacilityId);

        return new PaginatedResponseModel<TicketGridRowModel>
        {
            Items = items,
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalItems = total,
            Search = query.Search,
        };
    }

    public async Task<List<TicketGridRowModel>> RowsForTickets(IReadOnlyList<Guid> ticketIds, DateTime nowUtc)
    {
        if (ticketIds.Count == 0)
            return [];

        var userId = UserContextService.UserId;
        var wanted = ticketIds.ToList();
        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
        var rows = await ProjectRows(visibility.Apply(TenantContext.Ticket.AsNoTracking()).Where(x => wanted.Contains(x.Id)));
        var position = wanted.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
        rows = rows.OrderBy(x => position[x.TicketId]).ToList();
        // The queues show no card colour, so the company's colour rules are not evaluated for these rows (a fixed mode, whatever the company default is).
        return await BuildItems(rows, nowUtc, userId, BoardCardColorModeConstants.StageTime, null, null, null);
    }

    private static async Task<List<Row>> ProjectRows(IQueryable<TicketEntity> tickets)
        => await tickets
            .Select(x => new Row
            {
                TicketId = x.Id,
                Title = x.Title,
                CandidateId = x.CandidateId,
                CandidateFirst = x.Candidate!.FirstName,
                CandidateLast = x.Candidate.LastName,
                CandidateEmail = x.Candidate.Email,
                JobId = x.JobId,
                JobTitle = x.Job!.Title,
                PipelineId = x.Job.PipelineId,
                FacilityId = x.Job.FacilityId,
                FacilityName = x.Job.ClientFacility != null ? x.Job.ClientFacility.Name : x.Job.Facility,
                ClientId = x.Job.ClientFacility != null ? x.Job.ClientFacility.ClientId : (Guid?)null,
                ClientName = x.Job.ClientFacility != null ? x.Job.ClientFacility.Client!.Name : null,
                StageId = x.CurrentStageId,
                StageName = x.CurrentStage!.Name,
                StageKind = x.CurrentStage.Kind,
                CurrentStageEnteredAt = x.CurrentStageEnteredAt,
                AssignedToUserId = x.AssignedToUserId,
                BlockedReason = x.BlockedReason,
                IntegrityFlagged = x.IntegrityFlagged,
                IntegrationClientId = x.IntegrationClientId,
                Source = x.Source,
                LastActivityAt = x.ModifiedTimestamp,
                CustomFieldValues = x.CustomFieldValues,
            })
            .ToListAsync();

    /// <summary>The flattened rows (candidate, job, client, facility, stage, assignee, signals, licence states, availability, custom fields) for already-chosen, already-ordered ticket rows.</summary>
    private async Task<List<TicketGridRowModel>> BuildItems(List<Row> rows, DateTime now, Guid userId, BoardCardColorModeConstants? colorMode, Guid? savedViewId, Guid? clientId, Guid? facilityId)
    {
        var items = new List<TicketGridRowModel>(rows.Count);
        if (rows.Count > 0)
        {
            var ticketIds = rows.Select(x => x.TicketId).ToList();
            var signals = (await boardSignalsService.ListSignals(now, colorMode, savedViewId, clientId, facilityId, ticketIds)).Items
                .ToDictionary(x => x.TicketId);
            var names = await LoadUserNames(rows.Where(x => x.AssignedToUserId != null).Select(x => x.AssignedToUserId!.Value).Distinct().ToList());
            var clients = await LoadIntegrationClientNames(rows.Where(x => x.IntegrationClientId != null).Select(x => x.IntegrationClientId!.Value).Distinct().ToList());
            var confidential = await LoadConfidentialFieldIdsToHide(userId, rows.Any(x => x.CustomFieldValues.Count > 0));

            var canViewCandidates = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewCandidates);
            var today = DateOnly.FromDateTime(now);
            var licences = canViewCandidates
                ? await LicenceStateEngine.ForCandidates(TenantContext, rows.Select(x => x.CandidateId).ToList(), today)
                : [];
            var availableFrom = canViewCandidates ? await LoadAvailableFrom(rows, today) : [];

            foreach (var row in rows)
            {
                var values = confidential.Count == 0
                    ? new Dictionary<Guid, string?>(row.CustomFieldValues)
                    : row.CustomFieldValues.Where(x => !confidential.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value);

                items.Add(new TicketGridRowModel
                {
                    TicketId = row.TicketId,
                    Title = row.Title,
                    CandidateId = row.CandidateId,
                    CandidateName = $"{row.CandidateFirst} {row.CandidateLast}".Trim(),
                    JobId = row.JobId,
                    JobTitle = row.JobTitle,
                    ClientId = row.ClientId,
                    ClientName = row.ClientName,
                    FacilityId = row.FacilityId,
                    FacilityName = row.FacilityName,
                    PipelineId = row.PipelineId,
                    StageId = row.StageId,
                    StageName = row.StageName,
                    StageKind = row.StageKind,
                    CurrentStageEnteredAt = row.CurrentStageEnteredAt,
                    AssignedToUserId = row.AssignedToUserId,
                    AssignedToName = row.AssignedToUserId == null ? null : names.GetValueOrDefault(row.AssignedToUserId.Value),
                    BlockedReason = row.BlockedReason,
                    IntegrityFlagged = row.IntegrityFlagged,
                    IntegrationClientId = row.IntegrationClientId,
                    IntegrationClientName = row.IntegrationClientId == null ? null : clients.GetValueOrDefault(row.IntegrationClientId.Value),
                    Source = row.Source,
                    LastActivityAt = row.LastActivityAt,
                    CustomFieldValues = values,
                    AvailableFrom = availableFrom.TryGetValue(row.TicketId, out var from) ? from : null,
                    LicenceStates = licences.TryGetValue(row.CandidateId, out var states)
                        ? states.Where(x => x.Status == LicenceStatusConstants.Valid).Select(x => x.State).Distinct().Order(StringComparer.Ordinal).ToList()
                        : [],
                    Signals = signals.GetValueOrDefault(row.TicketId),
                });
            }
        }

        return items;
    }

    /// <summary>The query-side filters (everything the board does in the browser except the signal-based chips), ANDed.</summary>
    private static IQueryable<TicketEntity> ApplyFilters(IQueryable<TicketEntity> tickets, TicketGridQueryModel query, Guid userId)
    {
        if (query.PipelineId is { } pipelineId)
            tickets = tickets.Where(x => x.Job!.PipelineId == pipelineId);

        var assignees = query.AssigneeIds?.Where(x => x != Guid.Empty).Distinct().ToList() ?? [];
        var unassigned = query.Unassigned == true;
        if (assignees.Count > 0 && unassigned)
            tickets = tickets.Where(x => x.AssignedToUserId == null || assignees.Contains(x.AssignedToUserId.Value));
        else if (assignees.Count > 0)
            tickets = tickets.Where(x => x.AssignedToUserId != null && assignees.Contains(x.AssignedToUserId.Value));
        else if (unassigned)
            tickets = tickets.Where(x => x.AssignedToUserId == null);

        if (query.BlockedOnly == true)
            tickets = tickets.Where(x => x.BlockedReason != null);
        if (query.FlaggedOnly == true)
            tickets = tickets.Where(x => x.IntegrityFlagged);
        if (query.Chip == TicketGridChipConstants.MyTickets)
            tickets = tickets.Where(x => x.AssignedToUserId == userId);

        var search = query.Search?.Trim().ToLower();
        if (!string.IsNullOrEmpty(search))
        {
            tickets = tickets.Where(x =>
                (x.Candidate!.FirstName + " " + x.Candidate.LastName).ToLower().Contains(search)
                || x.Job!.Title.ToLower().Contains(search)
                || (x.Job.ClientFacility != null && (x.Job.ClientFacility.Name.ToLower().Contains(search) || x.Job.ClientFacility.Client!.Name.ToLower().Contains(search)))
                || (x.Job.ClientFacility == null && x.Job.Facility != null && x.Job.Facility.ToLower().Contains(search)));
        }

        return tickets;
    }

    /// <summary>Sorts by a grid column ("{column}" or "{column}:desc"); an empty or unknown order means longest in stage first. Every sort ends on the ticket id so pages never overlap.</summary>
    internal IQueryable<TicketEntity> ApplyOrder(IQueryable<TicketEntity> tickets, string? order)
    {
        var (column, descending) = TicketGridColumns.ParseOrder(order) ?? (TicketGridColumns.DaysInStage, true);
        IOrderedQueryable<TicketEntity> ordered = column switch
        {
            TicketGridColumns.Candidate => descending
                ? tickets.OrderByDescending(x => x.Candidate!.LastName).ThenByDescending(x => x.Candidate!.FirstName)
                : tickets.OrderBy(x => x.Candidate!.LastName).ThenBy(x => x.Candidate!.FirstName),
            TicketGridColumns.Job => descending ? tickets.OrderByDescending(x => x.Job!.Title) : tickets.OrderBy(x => x.Job!.Title),
            TicketGridColumns.Client => descending
                ? tickets.OrderByDescending(x => x.Job!.ClientFacility!.Client!.Name)
                : tickets.OrderBy(x => x.Job!.ClientFacility!.Client!.Name),
            TicketGridColumns.Facility => descending
                ? tickets.OrderByDescending(x => x.Job!.ClientFacility != null ? x.Job.ClientFacility.Name : x.Job.Facility)
                : tickets.OrderBy(x => x.Job!.ClientFacility != null ? x.Job.ClientFacility.Name : x.Job.Facility),
            TicketGridColumns.Stage => descending ? tickets.OrderByDescending(x => x.CurrentStage!.Name) : tickets.OrderBy(x => x.CurrentStage!.Name),
            // "Days in stage" descending (the most days first) is the earliest entry time first.
            TicketGridColumns.DaysInStage => descending ? tickets.OrderBy(x => x.CurrentStageEnteredAt) : tickets.OrderByDescending(x => x.CurrentStageEnteredAt),
            TicketGridColumns.Assignee => descending
                ? tickets.OrderByDescending(x => TenantContext.UserAccount.Where(u => u.UserId == x.AssignedToUserId).Select(u => u.FirstName + " " + u.LastName).FirstOrDefault())
                : tickets.OrderBy(x => TenantContext.UserAccount.Where(u => u.UserId == x.AssignedToUserId).Select(u => u.FirstName + " " + u.LastName).FirstOrDefault()),
            TicketGridColumns.Blocked => descending ? tickets.OrderByDescending(x => x.BlockedAt) : tickets.OrderBy(x => x.BlockedAt),
            TicketGridColumns.LastActivity => descending ? tickets.OrderByDescending(x => x.ModifiedTimestamp) : tickets.OrderBy(x => x.ModifiedTimestamp),
            _ => tickets.OrderBy(x => x.CurrentStageEnteredAt),
        };
        return ordered.ThenBy(x => x.Id);
    }

    /// <summary>One page of ticket ids in "Due first" order (Chunk 60a): ascending is the soonest stage due time first, so late tickets lead; descending is the latest first. A ticket with no clock (no target, OnHold or closed stage) is last in both
    /// directions, and ties end on the ticket id. Reads Id, CurrentStageEnteredAt, the stage kind and TargetDays of every ticket that passed the filters, the same few columns the signal chips already read.</summary>
    internal static async Task<List<Guid>> PageByDue(IQueryable<TicketEntity> tickets, bool descending, int skip, int take)
    {
        var clocks = await tickets
            .Select(x => new { x.Id, x.CurrentStageEnteredAt, Kind = x.CurrentStage!.Kind, x.CurrentStage.TargetDays })
            .ToListAsync();

        var keyed = clocks.Select(x => (x.Id, Due: SlaClock.StageDueAt(x.Kind, x.TargetDays, x.CurrentStageEnteredAt))).ToList();
        var withClock = keyed.Where(x => x.Due != null);
        var sorted = (descending ? withClock.OrderByDescending(x => x.Due) : withClock.OrderBy(x => x.Due)).ThenBy(x => x.Id)
            .Concat(keyed.Where(x => x.Due == null).OrderBy(x => x.Id));
        return sorted.Skip(skip).Take(take).Select(x => x.Id).ToList();
    }

    private async Task<Dictionary<Guid, string>> LoadUserNames(List<Guid> userIds)
        => userIds.Count == 0
            ? []
            : (await TenantContext.UserAccount.AsNoTracking()
                    .Where(x => userIds.Contains(x.UserId))
                    .Select(x => new { x.UserId, x.FirstName, x.LastName })
                    .ToListAsync())
                .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());

    private async Task<Dictionary<Guid, string>> LoadIntegrationClientNames(List<Guid> ids)
        => ids.Count == 0
            ? []
            : await TenantContext.IntegrationClient.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name);

    /// <summary>The confidential custom field ids to leave out for a caller without ViewConfidentialFields (the read-side twin of the board's rule); empty when nothing needs hiding. No query when no row carries a value.</summary>
    private async Task<HashSet<Guid>> LoadConfidentialFieldIdsToHide(Guid userId, bool anyValues)
    {
        if (!anyValues || await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialFields))
            return [];

        return (await TenantContext.CustomField.AsNoTracking().Where(x => x.IsConfidential).Select(x => x.Id).ToListAsync()).ToHashSet();
    }

    /// <summary>Per ticket, the first day its candidate says they can start (two queries: the candidate's wallet party by email, then the availability rows).</summary>
    private async Task<Dictionary<Guid, DateOnly>> LoadAvailableFrom(List<Row> rows, DateOnly today)
    {
        var emails = rows.Select(x => x.CandidateEmail?.Trim().ToLowerInvariant()).Where(x => !string.IsNullOrEmpty(x)).Select(x => x!).Distinct().ToList();
        if (emails.Count == 0)
            return [];

        var parties = await TenantContext.Party.AsNoTracking()
            .Where(x => x.CandidateEmail != null && emails.Contains(x.CandidateEmail))
            .Select(x => new { x.Id, x.CandidateEmail })
            .ToListAsync();
        if (parties.Count == 0)
            return [];

        var partyIds = parties.Select(x => x.Id).ToList();
        var windows = await TenantContext.CandidateAvailability.AsNoTracking()
            .Where(x => partyIds.Contains(x.PartyId))
            .Select(x => new { x.PartyId, x.Windows })
            .ToListAsync();

        var byEmail = new Dictionary<string, DateOnly>();
        foreach (var availability in windows)
        {
            var email = parties.First(x => x.Id == availability.PartyId).CandidateEmail!;
            var open = availability.Windows.Where(w => w.To >= today).OrderBy(w => w.From).FirstOrDefault();
            if (open != null)
                byEmail[email] = open.From < today ? today : open.From;
        }

        var result = new Dictionary<Guid, DateOnly>();
        foreach (var row in rows)
        {
            var email = row.CandidateEmail?.Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(email) && byEmail.TryGetValue(email, out var from))
                result[row.TicketId] = from;
        }

        return result;
    }

    private sealed class Row
    {
        public Guid TicketId { get; init; }
        public string Title { get; init; } = string.Empty;
        public Guid CandidateId { get; init; }
        public string CandidateFirst { get; init; } = string.Empty;
        public string CandidateLast { get; init; } = string.Empty;
        public string? CandidateEmail { get; init; }
        public Guid JobId { get; init; }
        public string JobTitle { get; init; } = string.Empty;
        public Guid PipelineId { get; init; }
        public Guid? FacilityId { get; init; }
        public string? FacilityName { get; init; }
        public Guid? ClientId { get; init; }
        public string? ClientName { get; init; }
        public Guid StageId { get; init; }
        public string StageName { get; init; } = string.Empty;
        public StageKindConstants StageKind { get; init; }
        public DateTime CurrentStageEnteredAt { get; init; }
        public Guid? AssignedToUserId { get; init; }
        public string? BlockedReason { get; init; }
        public bool IntegrityFlagged { get; init; }
        public Guid? IntegrationClientId { get; init; }
        public string? Source { get; init; }
        public DateTime LastActivityAt { get; init; }
        public Dictionary<Guid, string?> CustomFieldValues { get; init; } = [];
    }
}
