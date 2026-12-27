using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Hotlist.Models;
using Nullref.HireHub.Services.Core.Features.Hotlist.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Hotlist.Services;

public interface IHotlistService
{
    /// <summary>The caller's own hotlists and every list shared with the company, by name. The counts are the entries the caller may see.</summary>
    [QueryMethod]
    Task<ListItemsModel<HotlistModel>> List();

    /// <summary>One hotlist the caller owns or that is shared with the company; anything else is a 404 (never a 403 that would confirm it exists).</summary>
    [QueryMethod]
    Task<HotlistModel> Get(Guid id);

    /// <summary>A page of a hotlist's entries in list order. Entries the caller may not see are left out (a candidate needs ViewCandidates tenant-wide, a job must be one they can open and a confidential job needs access to it);
    /// client contacts are business contacts any signed-in staff user may read, like the clients themselves.</summary>
    [QueryMethod]
    Task<PaginatedResponseModel<HotlistItemModel>> ListItems(Guid id, HotlistItemListQueryModel query);

    /// <summary>Creates a hotlist owned by the caller. 409 <c>hotlist_name_taken</c> for a second list of the same name. Audited.</summary>
    [CommandMethod]
    Task<HotlistModel> Create(SaveHotlistModel model);

    /// <summary>Renames, describes or reshares a hotlist the caller owns (anyone else's is a 404). Audited.</summary>
    [CommandMethod]
    Task<HotlistModel> Update(Guid id, SaveHotlistModel model);

    /// <summary>Deletes a hotlist the caller owns and its entries (the entries first). The candidates, jobs and contacts themselves are untouched. Audited.</summary>
    [CommandMethod]
    Task Delete(Guid id);

    /// <summary>Adds candidates, jobs, contacts and the candidates of tickets to a hotlist the caller owns, at the end, at most 200 at a time. One row per entry asked for: added, already on the list (counts as done), not found or not available to the caller.
    /// 422 <c>hotlist_full</c> when the list would pass 2,000 entries. Audited once per call that adds anything.</summary>
    [CommandMethod]
    Task<HotlistBulkResultModel> AddItems(Guid id, AddHotlistItemsModel model);

    /// <summary>Takes entries off a hotlist the caller owns (by hotlist item id) and closes the gap in the order. Audited once per call that removes anything.</summary>
    [CommandMethod]
    Task<HotlistBulkResultModel> RemoveItems(Guid id, RemoveHotlistItemsModel model);

    /// <summary>Moves the chosen entries to the top or bottom of a hotlist the caller owns, or one place up or down. Audited.</summary>
    [CommandMethod]
    Task MoveItems(Guid id, MoveHotlistItemsModel model);

    /// <summary>Sends an email template to the candidates among the chosen entries, each from the candidate's newest application the caller may see (the template fills in job details from it), through the ticket email service so each send is
    /// recorded on the ticket and audited. Needs EditCandidates on that ticket. One row per entry: sent, or why not (not a candidate, no email address, no application to send from, not allowed).</summary>
    [CommandMethod]
    Task<HotlistBulkResultModel> EmailItems(Guid id, EmailHotlistModel model);

    /// <summary>Every visible entry of a list in order, for the CSV export. Internal caller only (no command or query).</summary>
    Task<(HotlistModel Hotlist, List<HotlistItemModel> Items)> ReadForExport(Guid id);
}

/// <summary>
/// Hotlists (Chunk 59b, AGENCY-WORKFLOW-PLAN.md): hand-kept lists of candidates, jobs and client contacts. Ownership, not a permission, gates every write (the saved-view rule): the owner edits, reorders, adds to, removes from,
/// shares and deletes; everyone in the tenant may open a list shared with the company, and an unowned private list is a 404. Reading an entry is gated by what the entry is: <b>candidates</b> need ViewCandidates tenant-wide,
/// <b>jobs</b> go through <see cref="TicketVisibility"/> (job-scoped grants and confidential jobs), <b>client contacts</b> are readable by any signed-in staff user, like the clients they belong to. A shared list therefore shows
/// each viewer only their part of it, and the counts say the same. Every change is audited. Write only here; entries are removed before their list.
/// </summary>
[ScopedLifetime]
public class HotlistService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IAuditService auditService,
    ITicketEmailService ticketEmailService)
    : ServiceBase(serviceConfiguration), IHotlistService
{
    /// <summary>The most entries one list may hold.</summary>
    public const int MaxItemsPerList = 2000;

    /// <summary>"Now" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateTime NowUtc() => DateTime.UtcNow;

    public async Task<ListItemsModel<HotlistModel>> List()
    {
        var userId = UserContextService.UserId;
        var lists = await TenantContext.Hotlist.AsNoTracking()
            .Where(x => x.OwnerUserId == userId || x.ShareScope == SavedViewShareScopeConstants.Tenant)
            .OrderBy(x => x.Name)
            .ToListAsync();
        return new ListItemsModel<HotlistModel> { Items = await ToModels(lists, userId) };
    }

    public async Task<HotlistModel> Get(Guid id)
    {
        var userId = UserContextService.UserId;
        var entity = await LoadReadable(id, track: false);
        return (await ToModels([entity], userId)).Single();
    }

    public async Task<PaginatedResponseModel<HotlistItemModel>> ListItems(Guid id, HotlistItemListQueryModel query)
    {
        query.Validate();
        await LoadReadable(id, track: false);

        var viewer = await Viewer.Resolve(jobAuthorizationService, UserContextService.UserId);
        var source = VisibleItems(viewer, id);

        if (query.Kind is { } kind)
        {
            source = kind switch
            {
                HotlistItemKindConstants.Candidate => source.Where(x => x.CandidateId != null),
                HotlistItemKindConstants.Job => source.Where(x => x.JobId != null),
                _ => source.Where(x => x.ClientContactId != null),
            };
        }

        var search = query.Search?.Trim().ToLower();
        if (!string.IsNullOrEmpty(search))
        {
            // The tenant text columns use a non-deterministic collation, which PostgreSQL cannot LIKE: match the names here (a list holds at most 2000 entries).
            var names = await source.Select(x => new
            {
                x.Id,
                Name = x.Candidate != null ? x.Candidate.FirstName + " " + x.Candidate.LastName
                    : x.Job != null ? x.Job.Title
                    : x.ClientContact != null ? x.ClientContact.FirstName + " " + x.ClientContact.LastName : "",
            }).ToListAsync();
            var matching = names.Where(x => x.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).Select(x => x.Id).ToList();
            source = source.Where(x => matching.Contains(x.Id));
        }

        var pageSize = query.PageSize < 1 ? 50 : Math.Min(query.PageSize, 200);
        var pageNumber = Math.Max(query.PageNumber, 1);
        var total = await source.CountAsync();
        var items = total == 0
            ? []
            : await ToItemModels(source.OrderBy(x => x.Ordinal).ThenBy(x => x.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize));

        return new PaginatedResponseModel<HotlistItemModel>
        {
            Items = items,
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalItems = total,
        };
    }

    public async Task<HotlistModel> Create(SaveHotlistModel model)
    {
        model.Validate();
        var userId = UserContextService.UserId;
        var name = model.Name.Trim();
        await EnsureNameFree(userId, name, null);

        var entity = new TenantEntity.Hotlist
        {
            Name = name,
            Description = HotlistRules.Clean(model.Description),
            OwnerUserId = userId,
            ShareScope = model.ShareScope,
        };
        TenantContext.Hotlist.Add(entity);
        await TenantContext.SaveChangesAsync();
        await Audit(entity.Id, AuditActionConstants.Create);
        return (await ToModels([entity], userId)).Single();
    }

    public async Task<HotlistModel> Update(Guid id, SaveHotlistModel model)
    {
        model.Validate();
        var userId = UserContextService.UserId;
        var entity = await LoadOwned(id);
        var name = model.Name.Trim();
        await EnsureNameFree(userId, name, id);

        entity.Name = name;
        entity.Description = HotlistRules.Clean(model.Description);
        entity.ShareScope = model.ShareScope;
        await TenantContext.SaveChangesAsync();
        await Audit(entity.Id, AuditActionConstants.Update);
        return (await ToModels([entity], userId)).Single();
    }

    public async Task Delete(Guid id)
    {
        var entity = await LoadOwned(id);
        var items = await TenantContext.HotlistItem.Where(x => x.HotlistId == id).ToListAsync();

        // Entries first, then the list (every FK is Restrict).
        TenantContext.HotlistItem.RemoveRange(items);
        TenantContext.Hotlist.Remove(entity);
        await TenantContext.SaveChangesAsync();
        await Audit(id, AuditActionConstants.Delete);
    }

    public async Task<HotlistBulkResultModel> AddItems(Guid id, AddHotlistItemsModel model)
    {
        model.Validate();
        var userId = UserContextService.UserId;
        var entity = await LoadOwned(id);
        var viewer = await Viewer.Resolve(jobAuthorizationService, userId);

        var results = new List<HotlistItemResultModel>();
        var existing = await TenantContext.HotlistItem.AsNoTracking()
            .Where(x => x.HotlistId == id)
            .Select(x => new { x.CandidateId, x.JobId, x.ClientContactId, x.Ordinal })
            .ToListAsync();
        var onList = new HashSet<(HotlistItemKindConstants, Guid)>();
        foreach (var row in existing)
        {
            if (row.CandidateId is { } c) onList.Add((HotlistItemKindConstants.Candidate, c));
            if (row.JobId is { } j) onList.Add((HotlistItemKindConstants.Job, j));
            if (row.ClientContactId is { } k) onList.Add((HotlistItemKindConstants.ClientContact, k));
        }

        var nextOrdinal = existing.Count == 0 ? 1 : existing.Max(x => x.Ordinal) + 1;

        // Candidates asked for directly and through tickets (the board / grid selection), once each, in the order asked.
        var candidateIds = (model.CandidateIds ?? []).ToList();
        if (model.TicketIds is { Count: > 0 } ticketIds)
        {
            var visibleTickets = viewer.Tickets.Apply(TenantContext.Ticket.AsNoTracking());
            var found = await visibleTickets.Where(x => ticketIds.Contains(x.Id)).Select(x => new { x.Id, x.CandidateId }).ToListAsync();
            foreach (var ticketId in ticketIds.Distinct())
            {
                var ticket = found.FirstOrDefault(x => x.Id == ticketId);
                if (ticket != null)
                    candidateIds.Add(ticket.CandidateId);
                else
                    results.Add(new HotlistItemResultModel { TargetId = ticketId, Kind = HotlistItemKindConstants.Candidate, Succeeded = false, Message = "That ticket was not found or you cannot see it." });
            }
        }

        var distinctCandidates = candidateIds.Distinct().ToList();
        var candidates = !viewer.CanViewCandidates || distinctCandidates.Count == 0
            ? []
            : await TenantContext.Candidate.AsNoTracking()
                .Where(x => distinctCandidates.Contains(x.Id))
                .Select(x => new { x.Id, x.FirstName, x.LastName })
                .ToDictionaryAsync(x => x.Id, x => $"{x.FirstName} {x.LastName}".Trim());

        var distinctJobs = (model.JobIds ?? []).Distinct().ToList();
        var jobs = distinctJobs.Count == 0
            ? []
            : await viewer.Tickets.ApplyToJobs(TenantContext.Job.AsNoTracking())
                .Where(x => distinctJobs.Contains(x.Id))
                .Select(x => new { x.Id, x.Title })
                .ToDictionaryAsync(x => x.Id, x => x.Title);

        var distinctContacts = (model.ClientContactIds ?? []).Distinct().ToList();
        var contacts = distinctContacts.Count == 0
            ? []
            : await TenantContext.ClientContact.AsNoTracking()
                .Where(x => distinctContacts.Contains(x.Id))
                .Select(x => new { x.Id, x.FirstName, x.LastName })
                .ToDictionaryAsync(x => x.Id, x => $"{x.FirstName} {x.LastName}".Trim());

        var toAdd = new List<TenantEntity.HotlistItem>();
        var now = NowUtc();

        void Try(HotlistItemKindConstants kind, Guid targetId, string? name, string notAvailable)
        {
            if (name == null)
            {
                results.Add(new HotlistItemResultModel { TargetId = targetId, Kind = kind, Succeeded = false, Message = notAvailable });
                return;
            }

            if (onList.Contains((kind, targetId)))
            {
                results.Add(new HotlistItemResultModel { TargetId = targetId, Kind = kind, Name = name, Succeeded = true, Message = "Already on the list." });
                return;
            }

            if (existing.Count + toAdd.Count >= MaxItemsPerList)
                throw new CodedUnprocessableException("hotlist_full", $"A hotlist holds at most {MaxItemsPerList:N0} entries. Remove some before adding more.");

            var item = new TenantEntity.HotlistItem
            {
                HotlistId = id,
                CandidateId = kind == HotlistItemKindConstants.Candidate ? targetId : null,
                JobId = kind == HotlistItemKindConstants.Job ? targetId : null,
                ClientContactId = kind == HotlistItemKindConstants.ClientContact ? targetId : null,
                AddedByUserId = userId,
                AddedAt = now,
                Ordinal = nextOrdinal++,
            };
            toAdd.Add(item);
            onList.Add((kind, targetId));
            results.Add(new HotlistItemResultModel { TargetId = targetId, Kind = kind, Name = name, Succeeded = true });
        }

        foreach (var candidateId in distinctCandidates)
            Try(HotlistItemKindConstants.Candidate, candidateId, candidates.GetValueOrDefault(candidateId), viewer.CanViewCandidates ? "Candidate not found." : "You need the View Candidates permission to add candidates.");
        foreach (var jobId in distinctJobs)
            Try(HotlistItemKindConstants.Job, jobId, jobs.GetValueOrDefault(jobId), "Job not found or you cannot open it.");
        foreach (var contactId in distinctContacts)
            Try(HotlistItemKindConstants.ClientContact, contactId, contacts.GetValueOrDefault(contactId), "Contact not found.");

        if (toAdd.Count > 0)
        {
            TenantContext.HotlistItem.AddRange(toAdd);
            Touch(entity);
            await TenantContext.SaveChangesAsync();
            await Audit(id, AuditActionConstants.Update);
        }

        return Summarise(results);
    }

    public async Task<HotlistBulkResultModel> RemoveItems(Guid id, RemoveHotlistItemsModel model)
    {
        model.Validate();
        var entity = await LoadOwned(id);

        var all = await TenantContext.HotlistItem.Where(x => x.HotlistId == id).OrderBy(x => x.Ordinal).ThenBy(x => x.Id).ToListAsync();
        var asked = model.ItemIds.Distinct().ToList();
        var results = new List<HotlistItemResultModel>();
        var removed = new List<TenantEntity.HotlistItem>();

        foreach (var itemId in asked)
        {
            var item = all.FirstOrDefault(x => x.Id == itemId);
            var kind = item == null ? HotlistItemKindConstants.Candidate : HotlistRules.KindOf(item.CandidateId, item.JobId, item.ClientContactId) ?? HotlistItemKindConstants.Candidate;
            if (item == null)
            {
                results.Add(new HotlistItemResultModel { TargetId = itemId, Kind = kind, Succeeded = false, Message = "Not on this hotlist." });
                continue;
            }

            removed.Add(item);
            results.Add(new HotlistItemResultModel { TargetId = itemId, Kind = kind, Succeeded = true });
        }

        if (removed.Count > 0)
        {
            TenantContext.HotlistItem.RemoveRange(removed);
            Renumber(all.Where(x => !removed.Contains(x)).ToList());
            Touch(entity);
            await TenantContext.SaveChangesAsync();
            await Audit(id, AuditActionConstants.Update);
        }

        return Summarise(results);
    }

    public async Task MoveItems(Guid id, MoveHotlistItemsModel model)
    {
        model.Validate();
        var entity = await LoadOwned(id);
        var viewer = await Viewer.Resolve(jobAuthorizationService, UserContextService.UserId);

        var all = await TenantContext.HotlistItem.Where(x => x.HotlistId == id).OrderBy(x => x.Ordinal).ThenBy(x => x.Id).ToListAsync();
        var visibleIds = (await VisibleItems(viewer, id).Select(x => x.Id).ToListAsync()).ToHashSet();
        var selected = model.ItemIds.Where(x => all.Any(i => i.Id == x)).ToHashSet();
        if (selected.Count == 0)
            throw new EntityNotFoundException(nameof(MoveItems));

        var order = HotlistRules.Move(all.Select(x => x.Id).ToList(), selected, visibleIds, model.Direction);
        var byId = all.ToDictionary(x => x.Id);
        Renumber(order.Select(x => byId[x]).ToList());
        Touch(entity);
        await TenantContext.SaveChangesAsync();
        await Audit(id, AuditActionConstants.Update);
    }

    public async Task<HotlistBulkResultModel> EmailItems(Guid id, EmailHotlistModel model)
    {
        model.Validate();
        await LoadReadable(id, track: false);
        var userId = UserContextService.UserId;
        var viewer = await Viewer.Resolve(jobAuthorizationService, userId);

        var templateExists = await TenantContext.EmailTemplate.AsNoTracking().AnyAsync(x => x.Id == model.EmailTemplateId);
        if (!templateExists)
            throw new EntityNotFoundException(nameof(EmailItems));

        var asked = model.ItemIds.Distinct().ToList();
        var items = await VisibleItems(viewer, id)
            .Where(x => asked.Contains(x.Id))
            .Select(x => new { x.Id, x.CandidateId, x.JobId, Name = x.Candidate != null ? x.Candidate.FirstName + " " + x.Candidate.LastName : null, Email = x.Candidate != null ? x.Candidate.Email : null })
            .ToListAsync();

        var results = new List<HotlistItemResultModel>();
        foreach (var itemId in asked)
        {
            var item = items.FirstOrDefault(x => x.Id == itemId);
            if (item == null)
            {
                results.Add(new HotlistItemResultModel { TargetId = itemId, Kind = HotlistItemKindConstants.Candidate, Succeeded = false, Message = "Not on this hotlist, or you cannot see it." });
                continue;
            }

            var name = item.Name?.Trim();
            if (item.CandidateId is not { } candidateId)
            {
                results.Add(new HotlistItemResultModel { TargetId = itemId, Kind = item.JobId != null ? HotlistItemKindConstants.Job : HotlistItemKindConstants.ClientContact, Succeeded = false, Message = "Only candidates can be emailed from a hotlist." });
                continue;
            }

            if (string.IsNullOrWhiteSpace(item.Email))
            {
                results.Add(new HotlistItemResultModel { TargetId = itemId, Kind = HotlistItemKindConstants.Candidate, Name = name, Succeeded = false, Message = "No email address on file." });
                continue;
            }

            var ticketId = await viewer.Tickets.Apply(TenantContext.Ticket.AsNoTracking())
                .Where(x => x.CandidateId == candidateId)
                .OrderByDescending(x => x.CreatedTimestamp)
                .Select(x => (Guid?)x.Id)
                .FirstOrDefaultAsync();
            if (ticketId == null)
            {
                results.Add(new HotlistItemResultModel { TargetId = itemId, Kind = HotlistItemKindConstants.Candidate, Name = name, Succeeded = false, Message = "No application you can see to send from; templates fill in job details from one." });
                continue;
            }

            if (!await jobAuthorizationService.HasResourcePermission(userId, ticketId.Value, JobResourceKind.Ticket, PermissionConstants.EditCandidates))
            {
                results.Add(new HotlistItemResultModel { TargetId = itemId, Kind = HotlistItemKindConstants.Candidate, Name = name, Succeeded = false, Message = "Not authorized to email this candidate." });
                continue;
            }

            try
            {
                await ticketEmailService.Send(ticketId.Value, new SendTicketEmailModel { EmailTemplateId = model.EmailTemplateId });
                results.Add(new HotlistItemResultModel { TargetId = itemId, Kind = HotlistItemKindConstants.Candidate, Name = name, Succeeded = true });
            }
            catch (Exception ex)
            {
                results.Add(new HotlistItemResultModel { TargetId = itemId, Kind = HotlistItemKindConstants.Candidate, Name = name, Succeeded = false, Message = ex.Message });
            }
        }

        return Summarise(results);
    }

    public async Task<(HotlistModel Hotlist, List<HotlistItemModel> Items)> ReadForExport(Guid id)
    {
        var userId = UserContextService.UserId;
        var entity = await LoadReadable(id, track: false);
        var model = (await ToModels([entity], userId)).Single();
        var viewer = await Viewer.Resolve(jobAuthorizationService, userId);
        var items = await ToItemModels(VisibleItems(viewer, id).OrderBy(x => x.Ordinal).ThenBy(x => x.Id));
        return (model, items);
    }

    // ---- loading and rules

    /// <summary>A list the caller owns or that is shared with the company; anything else is the same 404 as a missing one.</summary>
    private async Task<TenantEntity.Hotlist> LoadReadable(Guid id, bool track)
    {
        var userId = UserContextService.UserId;
        var query = track ? TenantContext.Hotlist : TenantContext.Hotlist.AsNoTracking();
        return await query.FirstOrDefaultAsync(x => x.Id == id && (x.OwnerUserId == userId || x.ShareScope == SavedViewShareScopeConstants.Tenant))
            ?? throw new KeyNotFoundException($"{nameof(LoadReadable)}: Hotlist {id} not found.");
    }

    /// <summary>A list the caller owns; someone else's (shared or not) is a 404, as for a saved view.</summary>
    private async Task<TenantEntity.Hotlist> LoadOwned(Guid id)
    {
        var userId = UserContextService.UserId;
        var entity = await TenantContext.Hotlist.FirstOrDefaultAsync(x => x.Id == id);
        if (entity == null || entity.OwnerUserId != userId)
            throw new KeyNotFoundException($"{nameof(LoadOwned)}: Hotlist {id} not found.");
        return entity;
    }

    private async Task EnsureNameFree(Guid ownerId, string name, Guid? exceptId)
    {
        var lower = name.ToLower();
        if (await TenantContext.Hotlist.AsNoTracking().AnyAsync(x => x.OwnerUserId == ownerId && x.Name.ToLower() == lower && x.Id != exceptId))
            throw new ConflictException("hotlist_name_taken", $"You already have a hotlist called {name}.");
    }

    /// <summary>Marks the list itself as changed so its modified time moves when only its entries did.</summary>
    private void Touch(TenantEntity.Hotlist entity) => TenantContext.Entry(entity).State = EntityState.Modified;

    private static void Renumber(List<TenantEntity.HotlistItem> inOrder)
    {
        for (var i = 0; i < inOrder.Count; i++)
        {
            if (inOrder[i].Ordinal != i + 1)
                inOrder[i].Ordinal = i + 1;
        }
    }

    private static HotlistBulkResultModel Summarise(List<HotlistItemResultModel> results) => new()
    {
        Items = results,
        SucceededCount = results.Count(x => x.Succeeded),
        FailedCount = results.Count(x => !x.Succeeded),
    };

    private Task Audit(Guid hotlistId, AuditActionConstants action)
        => auditService.Log(AuditSubjectTypeConstants.Hotlist, hotlistId, action, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

    /// <summary>What the caller may see, resolved once per call.</summary>
    private sealed class Viewer
    {
        public bool CanViewCandidates { get; private init; }

        public TicketVisibility Tickets { get; private init; } = null!;

        public static async Task<Viewer> Resolve(IJobAuthorizationService authorization, Guid userId) => new()
        {
            CanViewCandidates = await authorization.HasTenantWidePermission(userId, PermissionConstants.ViewCandidates),
            Tickets = await TicketVisibility.Resolve(authorization, userId),
        };
    }

    /// <summary>The list's entries the viewer may see: candidates with ViewCandidates, jobs they can open, contacts always.</summary>
    private IQueryable<TenantEntity.HotlistItem> VisibleItems(Viewer viewer, Guid hotlistId)
    {
        var canViewCandidates = viewer.CanViewCandidates;
        var visibleJobIds = viewer.Tickets.ApplyToJobs(TenantContext.Job.AsNoTracking()).Select(x => x.Id);
        return TenantContext.HotlistItem.AsNoTracking()
            .Where(x => x.HotlistId == hotlistId)
            .Where(x => (x.CandidateId != null && canViewCandidates)
                || (x.JobId != null && visibleJobIds.Contains(x.JobId.Value))
                || x.ClientContactId != null);
    }

    // ---- wire models

    private async Task<List<HotlistModel>> ToModels(List<TenantEntity.Hotlist> lists, Guid viewerUserId)
    {
        if (lists.Count == 0)
            return [];

        var ids = lists.Select(x => x.Id).ToList();
        var viewer = await Viewer.Resolve(jobAuthorizationService, viewerUserId);
        var canViewCandidates = viewer.CanViewCandidates;
        var visibleJobIds = viewer.Tickets.ApplyToJobs(TenantContext.Job.AsNoTracking()).Select(x => x.Id);

        var counts = await TenantContext.HotlistItem.AsNoTracking()
            .Where(x => ids.Contains(x.HotlistId))
            .Where(x => (x.CandidateId != null && canViewCandidates)
                || (x.JobId != null && visibleJobIds.Contains(x.JobId.Value))
                || x.ClientContactId != null)
            .GroupBy(x => x.HotlistId)
            .Select(g => new
            {
                HotlistId = g.Key,
                Candidates = g.Count(x => x.CandidateId != null),
                Jobs = g.Count(x => x.JobId != null),
                Contacts = g.Count(x => x.ClientContactId != null),
            })
            .ToDictionaryAsync(x => x.HotlistId);

        var ownerIds = lists.Select(x => x.OwnerUserId).Distinct().ToList();
        var owners = (await TenantContext.UserAccount.AsNoTracking()
                .Where(x => ownerIds.Contains(x.UserId))
                .Select(x => new { x.UserId, x.FirstName, x.LastName })
                .ToListAsync())
            .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());

        return lists.Select(x =>
        {
            counts.TryGetValue(x.Id, out var count);
            return new HotlistModel
            {
                Id = x.Id,
                Name = x.Name,
                Description = x.Description,
                OwnerUserId = x.OwnerUserId,
                OwnerName = owners.GetValueOrDefault(x.OwnerUserId),
                ShareScope = x.ShareScope,
                IsOwner = x.OwnerUserId == viewerUserId,
                CandidateCount = count?.Candidates ?? 0,
                JobCount = count?.Jobs ?? 0,
                ClientContactCount = count?.Contacts ?? 0,
                ItemCount = (count?.Candidates ?? 0) + (count?.Jobs ?? 0) + (count?.Contacts ?? 0),
                ModifiedTimestamp = x.ModifiedTimestamp,
            };
        }).ToList();
    }

    private sealed class ItemRow
    {
        public Guid Id { get; set; }
        public int Ordinal { get; set; }
        public Guid? CandidateId { get; set; }
        public Guid? JobId { get; set; }
        public Guid? ClientContactId { get; set; }
        public Guid AddedByUserId { get; set; }
        public DateTime AddedAt { get; set; }
        public string? CandidateFirst { get; set; }
        public string? CandidateLast { get; set; }
        public string? CandidateEmail { get; set; }
        public string? CandidatePhone { get; set; }
        public string? CandidateSource { get; set; }
        public string? JobTitle { get; set; }
        public string? JobFacility { get; set; }
        public string? JobClient { get; set; }
        public string? ContactFirst { get; set; }
        public string? ContactLast { get; set; }
        public string? ContactTitle { get; set; }
        public string? ContactEmail { get; set; }
        public string? ContactPhone { get; set; }
        public string? ContactClient { get; set; }
        public Guid? ContactClientId { get; set; }
    }

    /// <summary>Entries (already limited to what the viewer may see and to one page) to wire models: names, details, the candidate's first open availability day and who added each.</summary>
    private async Task<List<HotlistItemModel>> ToItemModels(IQueryable<TenantEntity.HotlistItem> page)
    {
        var rows = await page.Select(x => new ItemRow
        {
            Id = x.Id,
            Ordinal = x.Ordinal,
            CandidateId = x.CandidateId,
            JobId = x.JobId,
            ClientContactId = x.ClientContactId,
            AddedByUserId = x.AddedByUserId,
            AddedAt = x.AddedAt,
            CandidateFirst = x.Candidate != null ? x.Candidate.FirstName : null,
            CandidateLast = x.Candidate != null ? x.Candidate.LastName : null,
            CandidateEmail = x.Candidate != null ? x.Candidate.Email : null,
            CandidatePhone = x.Candidate != null ? x.Candidate.Phone : null,
            CandidateSource = x.Candidate != null ? x.Candidate.Source : null,
            JobTitle = x.Job != null ? x.Job.Title : null,
            JobFacility = x.Job != null ? (x.Job.ClientFacility != null ? x.Job.ClientFacility.Name : x.Job.Facility) : null,
            JobClient = x.Job != null && x.Job.ClientFacility != null ? x.Job.ClientFacility.Client!.Name : null,
            ContactFirst = x.ClientContact != null ? x.ClientContact.FirstName : null,
            ContactLast = x.ClientContact != null ? x.ClientContact.LastName : null,
            ContactTitle = x.ClientContact != null ? x.ClientContact.Title : null,
            ContactEmail = x.ClientContact != null ? x.ClientContact.Email : null,
            ContactPhone = x.ClientContact != null ? x.ClientContact.Phone : null,
            ContactClient = x.ClientContact != null ? x.ClientContact.Client!.Name : null,
            ContactClientId = x.ClientContact != null ? x.ClientContact.ClientId : (Guid?)null,
        }).ToListAsync();

        var availability = await LoadAvailableFrom(rows);
        var userIds = rows.Select(x => x.AddedByUserId).Distinct().ToList();
        var users = userIds.Count == 0
            ? []
            : (await TenantContext.UserAccount.AsNoTracking()
                    .Where(x => userIds.Contains(x.UserId))
                    .Select(x => new { x.UserId, x.FirstName, x.LastName })
                    .ToListAsync())
                .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());

        return rows.Select(x =>
        {
            var kind = HotlistRules.KindOf(x.CandidateId, x.JobId, x.ClientContactId) ?? HotlistItemKindConstants.Candidate;
            var item = new HotlistItemModel
            {
                Id = x.Id,
                Kind = kind,
                Ordinal = x.Ordinal,
                CandidateId = x.CandidateId,
                JobId = x.JobId,
                ClientContactId = x.ClientContactId,
                AddedByUserId = x.AddedByUserId,
                AddedByName = users.GetValueOrDefault(x.AddedByUserId),
                AddedAt = x.AddedAt,
            };
            switch (kind)
            {
                case HotlistItemKindConstants.Candidate:
                    item.Name = $"{x.CandidateFirst} {x.CandidateLast}".Trim();
                    item.Detail = x.CandidateSource;
                    item.Email = x.CandidateEmail;
                    item.Phone = x.CandidatePhone;
                    item.AvailableFrom = availability.TryGetValue(x.Id, out var from) ? from : null;
                    break;
                case HotlistItemKindConstants.Job:
                    item.Name = x.JobTitle ?? string.Empty;
                    item.Detail = string.Join(", ", new[] { x.JobClient, x.JobFacility }.Where(s => !string.IsNullOrWhiteSpace(s)));
                    break;
                default:
                    item.Name = $"{x.ContactFirst} {x.ContactLast}".Trim();
                    item.Detail = string.Join(", ", new[] { x.ContactTitle, x.ContactClient }.Where(s => !string.IsNullOrWhiteSpace(s)));
                    item.Email = x.ContactEmail;
                    item.Phone = x.ContactPhone;
                    item.ClientId = x.ContactClientId;
                    break;
            }

            if (string.IsNullOrEmpty(item.Detail))
                item.Detail = null;
            return item;
        }).ToList();
    }

    /// <summary>Per entry, the first day its candidate says they can start (the candidate's wallet party by email, then the availability rows), the same reading the pipeline grid makes.</summary>
    private async Task<Dictionary<Guid, DateOnly>> LoadAvailableFrom(List<ItemRow> rows)
    {
        var emails = rows.Where(x => x.CandidateId != null).Select(x => x.CandidateEmail?.Trim().ToLowerInvariant()).Where(x => !string.IsNullOrEmpty(x)).Select(x => x!).Distinct().ToList();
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

        var today = DateOnly.FromDateTime(NowUtc());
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
            if (row.CandidateId != null && !string.IsNullOrEmpty(email) && byEmail.TryGetValue(email, out var from))
                result[row.Id] = from;
        }

        return result;
    }
}
