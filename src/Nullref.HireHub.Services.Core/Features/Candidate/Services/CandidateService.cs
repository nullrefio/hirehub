using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using Nullref.Common.EFFunctional;
using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Automation.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Export.Utilities;
using Nullref.HireHub.Services.Core.Features.Geography.Models;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Candidate.Services;

public interface ICandidateService
{
    [QueryMethod]
    Task<PaginatedResponseModel<CandidateModel>> List(CandidateListQueryModel query);
    [QueryMethod]
    Task<CandidateModel> Get(Guid id);
    [CommandMethod]
    Task<CandidateModel> Create(CreateCandidateModel model);
    [CommandMethod]
    Task<CandidateModel> Update(Guid id, UpdateCandidateModel model);

    /// <summary>Writes an effective-dated CandidateSourceHistory row and updates the
    /// Candidate.Source cache in the same SaveChanges (TIER0-CHUNK4-SPEC.md §3.5). Also the code
    /// path Create/Update themselves call when their own Source field changes — there is
    /// deliberately no direct-write path to Candidate.Source left anywhere in this service, so
    /// every change is historized, not only ones made through this dedicated endpoint.</summary>
    [CommandMethod]
    Task<CandidateModel> SetSource(Guid candidateId, SetCandidateSourceModel model);

    /// <summary>Chunk 68a: sets the candidate's home city, state and ZIP (and derives the ZIP-centre point); the three fields only, a blank one clears it, no street address exists. 422 for a malformed ZIP or an unknown state. A well-formed ZIP that is not a ZCTA is kept with no point
    /// (<see cref="CandidateModel.HasHomePoint"/> false). Audited (Update, Recruiting) only when something changed. 404 for an unknown candidate.</summary>
    [CommandMethod]
    Task<CandidateModel> SetHomeLocation(Guid candidateId, SetCandidateHomeLocationModel model);

    [QueryMethod]
    Task<ListItemsModel<CandidateSourceHistoryModel>> GetSourceHistory(Guid candidateId);

    /// <summary>Adds a trimmed tag (TIER0-CHUNK8-SPEC.md §0 Decisions 9/10). Idempotent: a tag
    /// already present (case-sensitive) is a no-op success. Rejects a 21st distinct tag.</summary>
    [CommandMethod]
    Task<CandidateModel> AddTag(Guid candidateId, AddCandidateTagModel model);

    /// <summary>Idempotent: removing a tag that isn't present is a no-op success (Decision 10).</summary>
    [CommandMethod]
    Task<CandidateModel> RemoveTag(Guid candidateId, RemoveCandidateTagModel model);

    /// <summary>Appends a CandidateNote, attributed to UserContextService.UserId. Does NOT call
    /// IAuditService.Log (Decision 14).</summary>
    [CommandMethod]
    Task<CandidateNoteModel> AddNote(Guid candidateId, AddCandidateNoteModel model);

    /// <summary>Oldest-first (Decision 7's own read-top-to-bottom shape).</summary>
    [QueryMethod]
    Task<ListItemsModel<CandidateNoteModel>> GetNotes(Guid candidateId);

    /// <summary>Merges Candidate.CreatedTimestamp + CandidateSourceHistory +
    /// non-WasSkipped TicketStageTransition rows (confidentiality-filtered) into one
    /// chronologically ordered list (TIER0-CHUNK8-SPEC.md §0 Decisions 6/7). Deliberately never
    /// reads AuditEntry — see Decision 6's doc comment below.</summary>
    [QueryMethod]
    Task<ListItemsModel<CandidateTimelineEventModel>> GetTimeline(Guid candidateId);

    /// <summary>Stores the file (IResumeStorageService), attempts a best-effort parse
    /// (IResumeParsingService — independently, a parse failure must not prevent the store from
    /// having already succeeded), persists ResumeUrl/ResumeFileName, and audits exactly like
    /// Update would (Decision 4 — this DOES call IAuditService.Log, unlike AddTag/RemoveTag/
    /// AddNote, because it touches the same fields Update would).</summary>
    [CommandMethod]
    Task<CandidateResumeUploadResultModel> UploadResume(Guid candidateId, UploadCandidateResumeModel model);

    /// <summary>Tags a batch of candidates in one call, partial-success/per-item
    /// (TIER0-CHUNK14-SPEC.md §0 Decisions 3/5) — a single tenant-wide EditCandidates check up
    /// front (no job-scoping exists for candidates today), then AddTag per candidate, catching
    /// and recording per-item failures rather than aborting the batch. Rejects the whole request
    /// up front (no partial writes) when CandidateIds.Count exceeds BulkActionMaxItems.</summary>
    [CommandMethod]
    Task<ListItemsModel<BulkActionResultModel>> BulkTag(BulkTagModel model);

    /// <summary>Imports Candidate rows from a CSV stream into the talent pool — never a Ticket
    /// (TIER0-CHUNK14-SPEC.md §0 Decision 2). Fixed columns, header row required:
    /// FirstName,LastName,Email,Phone,Source. FirstName/LastName required per row; a blank Source
    /// defaults to "CSV Import". Partial-success/per-item, same shape as the bulk actions
    /// (Decision 5) — a malformed row is a per-row failure, not a request-aborting error. Rejects
    /// the whole request up front (no partial writes) when the row count exceeds
    /// CsvImportMaxRows.</summary>
    [CommandMethod]
    Task<ListItemsModel<CsvImportRowResultModel>> ImportCsv(Stream csvStream);

    /// <summary>POST /candidates/refer — creates a ticket-less Candidate in the talent pool with
    /// Source unconditionally "Referral" and ReferredByUserId set to the caller
    /// (TIER0-CHUNK14-SPEC.md §0 Decisions 7-9). Deliberately reachable by ANY authenticated user,
    /// no permission check of any kind — see CandidateController.Refer's
    /// [HasPermissionSkipValidate] and this method's own AGENTS.md entry before "fixing" that.</summary>
    [CommandMethod]
    Task<CandidateModel> Refer(ReferCandidateModel model);
}

[ScopedLifetime]
public class CandidateService(
    IServiceConfiguration serviceConfiguration,
    IAuditService auditService,
    IResumeStorageService resumeStorageService,
    IResumeParsingService resumeParsingService,
    IJobAuthorizationService jobAuthorizationService,
    IAutomationTriggerService automationTriggerService)
    : ServiceBase(serviceConfiguration), ICandidateService
{
    public const int MaxTagsPerCandidate = 20;

    /// <summary>TIER0-CHUNK14-SPEC.md §0 Decision 6 — a flat cap on BulkTag, shared with
    /// TicketService.BulkActionMaxItems (same number, same reasoning, defined separately here
    /// since CandidateService has no dependency on TicketService).</summary>
    public const int BulkActionMaxItems = 200;

    /// <summary>TIER0-CHUNK14-SPEC.md §0 Decision 6 — the CSV-import row-count cap.</summary>
    public const int CsvImportMaxRows = 500;

    public async Task<PaginatedResponseModel<CandidateModel>> List(CandidateListQueryModel query)
    {
        query.Validate();

        // TIER0-CHUNK14-SPEC.md §0 Decision 1: the talent pool is a query, not a new entity or
        // storage concept — a Candidate with zero Tickets, OR whose every Ticket sits on a
        // Sourced-milestone stage (StageMilestoneConstants.Sourced: "Sourced by a recruiter; has
        // not applied", confirmed against Infrastructure/StageMilestoneConstants.cs per spec §2).
        // A Candidate with even one Ticket past the Sourced milestone has applied/been moved
        // along a real pipeline and is no longer pool-only.
        //
        // query.Search is applied explicitly here (case-insensitive contains on FirstName,
        // LastName, Email and the "First Last" full name) rather than via ApplySearch(): the
        // framework's [IncludeFullTextSearch] path left the list unfiltered for this entity, and
        // its Contains is also case-sensitive on a case-sensitive collation.
        var search = query.Search?.Trim().ToLower();
        var hasSearch = !string.IsNullOrEmpty(search);

        // Chunk 53c: "Licensed in": the ids of the candidates with a Verified, unexpired licence for one of the states (a compact licence counts for every member state), resolved first
        // and then folded in as a plain IN check, like the ticket filter does. A filter that matches nobody gives an empty page, not an unfiltered one.
        var licensedStates = query.LicensedInStates();
        var licensedIds = licensedStates.Count == 0 ? null : await LicenceStateEngine.CandidateIdsLicensedIn(TenantContext, licensedStates, DateOnly.FromDateTime(DateTime.UtcNow));

        // Chunk 66a: the bench filters. With availableWithinDays the ids come from the bench engine (on the bench, then the specialty and bench-state narrowing); a specialty alone matches availability rows. Like the licence ids they
        // are folded in as an IN check, and a filter that matches nobody gives an empty page.
        List<Guid>? benchIds = null;
        if (query.AvailableWithinDays is { } days)
        {
            var now = DateTime.UtcNow;
            benchIds = await BenchEngine.CandidateIds(TenantContext, days, query.Specialty, query.BenchState, DateOnly.FromDateTime(now), now);
        }
        else if (!string.IsNullOrWhiteSpace(query.Specialty))
        {
            benchIds = await BenchEngine.CandidateIdsWithSpecialty(TenantContext, query.Specialty);
        }

        // Chunk 68c: the radius filter. The origin comes first (404 / 422 before any work), the candidates inside the box and the exact radius next; the other filters then apply to those ids.
        List<NearCandidate>? near = null;
        if (query.HasNearFilter())
        {
            var origin = await GeoSearch.ResolveOrigin(TenantContext, ZipCentroids.Shared, query.NearFacilityId, query.NearZip);
            near = await GeoSearch.CandidatesWithin(TenantContext, origin, query.WithinMiles!.Value);
        }

        var nearIds = near?.Select(x => x.Id).ToList();

        var filtered = TenantContext.Candidate
            .AsNoTracking()
            .WhereIf(nearIds != null, x => nearIds!.Contains(x.Id))
            .WhereIf(licensedIds != null, x => licensedIds!.Contains(x.Id))
            .WhereIf(benchIds != null, x => benchIds!.Contains(x.Id))
            .WhereIf(query.InTalentPoolOnly, x =>
                !x.Tickets.Any() || x.Tickets.All(t => t.CurrentStage!.Milestone == StageMilestoneConstants.Sourced))
            .WhereIf(hasSearch, x =>
                x.FirstName.ToLower().Contains(search!)
                || x.LastName.ToLower().Contains(search!)
                || (x.FirstName + " " + x.LastName).ToLower().Contains(search!)
                || (x.Email != null && x.Email.ToLower().Contains(search!)));

        if (near == null)
        {
            return await filtered
                .OrderBy(x => x.LastName).ThenBy(x => x.FirstName)
                .Mapper(query, x => x.ToModel())
                .ApplySort()
                .ToPagedModel();
        }

        // Nearest first, then last and first name (learning 60a: a rule SQL cannot order by is cheaper to sort in memory over a few projected columns, then page the ids). The caller's Order is not applied here.
        var milesById = near.ToDictionary(x => x.Id, x => x.Miles);
        var names = await filtered.Select(x => new { x.Id, x.LastName, x.FirstName }).ToListAsync();
        var ordered = names
            .OrderBy(x => milesById[x.Id])
            .ThenBy(x => x.LastName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.FirstName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();

        var pageSize = query.PageSize < 1 ? 25 : Math.Min(query.PageSize, 200);
        var pageNumber = Math.Max(query.PageNumber, 1);
        var pageIds = ordered.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList();
        var rows = pageIds.Count == 0
            ? []
            : (await TenantContext.Candidate.AsNoTracking().Where(x => pageIds.Contains(x.Id)).ToListAsync()).ToDictionary(x => x.Id);

        return new PaginatedResponseModel<CandidateModel>
        {
            Items = pageIds.Where(rows.ContainsKey).Select(id =>
            {
                var model = rows[id].ToModel();
                model.DistanceMiles = milesById[id];
                return model;
            }).ToList(),
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalItems = ordered.Count,
        };
    }

    public async Task<CandidateModel> Get(Guid id)
    {
        var entity = await TenantContext.Candidate.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Get));
        return entity.ToModel();
    }

    public async Task<CandidateModel> Create(CreateCandidateModel model)
    {
        var entity = new TenantDataContext.Entity.Candidate
        {
            FirstName = model.FirstName,
            LastName = model.LastName,
            Email = model.Email,
            Phone = model.Phone,
            ResumeUrl = model.ResumeUrl,
        };

        TenantContext.Candidate.Add(entity);
        await TenantContext.SaveChangesAsync();

        // TIER0-CHUNK17-SPEC.md Section 5 -- fired after this SaveChangesAsync commits, awaited
        // inline (not detached) so the scoped TenantDataContext is not disposed out from under
        // it; never throws out to this caller.
        await automationTriggerService.Fire(AutomationTriggerKindConstants.CandidateCreated, candidateId: entity.Id);

        // Source goes through the same history-writing path Update/SetSource use, rather than a
        // direct field assignment above, so a Candidate's very first Source value opens its
        // history the same way a later change does (TIER0-CHUNK4-SPEC.md §3.5).
        if (model.Source != null)
            await WriteSourceHistory(entity, model.Source);

        await auditService.Log(AuditSubjectTypeConstants.Candidate, entity.Id, AuditActionConstants.Create,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        return entity.ToModel();
    }

    public async Task<CandidateModel> Update(Guid id, UpdateCandidateModel model)
    {
        var entity = await TenantContext.Candidate
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        entity.FirstName = model.FirstName;
        entity.LastName = model.LastName;
        entity.Email = model.Email;
        entity.Phone = model.Phone;
        entity.ResumeUrl = model.ResumeUrl;

        await TenantContext.SaveChangesAsync();

        // See Create's comment — Source is never assigned directly; it always goes through the
        // history-writing helper, which itself no-ops when the value hasn't changed.
        if (entity.Source != model.Source)
            await WriteSourceHistory(entity, model.Source);

        await auditService.Log(AuditSubjectTypeConstants.Candidate, entity.Id, AuditActionConstants.Update,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        return entity.ToModel();
    }

    public async Task<CandidateModel> SetSource(Guid candidateId, SetCandidateSourceModel model)
    {
        var entity = await TenantContext.Candidate
            .FirstOrDefaultAsync(x => x.Id == candidateId)
            .ThrowIfNotFoundAsync(nameof(SetSource));

        await WriteSourceHistory(entity, model.Source);

        return entity.ToModel();
    }

    public async Task<CandidateModel> SetHomeLocation(Guid candidateId, SetCandidateHomeLocationModel model)
    {
        model.Validate();

        var entity = await TenantContext.Candidate
            .FirstOrDefaultAsync(x => x.Id == candidateId)
            .ThrowIfNotFoundAsync(nameof(SetHomeLocation));

        if (CandidateHomeLocation.Apply(entity, model.HomeCity, model.HomeState, model.HomePostalCode, ZipCentroids.Shared))
        {
            await TenantContext.SaveChangesAsync();
            await auditService.Log(AuditSubjectTypeConstants.Candidate, entity.Id, AuditActionConstants.Update,
                DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        }

        return entity.ToModel();
    }

    public async Task<ListItemsModel<CandidateSourceHistoryModel>> GetSourceHistory(Guid candidateId)
        => new ListItemsModel<CandidateSourceHistoryModel>
        {
            Items = await TenantContext.CandidateSourceHistory.AsNoTracking()
            .Where(x => x.CandidateId == candidateId)
            .OrderByDescending(x => x.ValidFrom)
            .Select(x => x.ToModel())
            .ToListAsync()
        };

    public async Task<CandidateModel> AddTag(Guid candidateId, AddCandidateTagModel model)
    {
        model.Validate();

        var entity = await TenantContext.Candidate
            .FirstOrDefaultAsync(x => x.Id == candidateId)
            .ThrowIfNotFoundAsync(nameof(AddTag));

        var tag = model.Tag.Trim();

        if (entity.Tags.Contains(tag))
            return entity.ToModel(); // idempotent no-op (Decision 9's duplicate-add rule)

        if (entity.Tags.Count >= MaxTagsPerCandidate)
            throw new InvalidOperationException($"A candidate may have at most {MaxTagsPerCandidate} tags.");

        // Replace the list rather than mutate in place — EF compares converted/array-column
        // snapshots, and TicketService's own doc comment on the equivalent jsonb case warns that
        // mutating in place is the classic way to have an edit silently not persist.
        entity.Tags = [.. entity.Tags, tag];

        await TenantContext.SaveChangesAsync();

        // TIER0-CHUNK17-SPEC.md Section 5 -- fired after this SaveChangesAsync commits. Not
        // reached on the idempotent no-op return above (duplicate tag) -- TagApplied fires only
        // when a tag was actually newly applied.
        await automationTriggerService.Fire(AutomationTriggerKindConstants.TagApplied, candidateId: candidateId);

        return entity.ToModel();
    }

    public async Task<CandidateModel> RemoveTag(Guid candidateId, RemoveCandidateTagModel model)
    {
        var entity = await TenantContext.Candidate
            .FirstOrDefaultAsync(x => x.Id == candidateId)
            .ThrowIfNotFoundAsync(nameof(RemoveTag));

        if (!entity.Tags.Contains(model.Tag))
            return entity.ToModel(); // idempotent no-op (Decision 10)

        entity.Tags = entity.Tags.Where(x => x != model.Tag).ToList();

        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<CandidateNoteModel> AddNote(Guid candidateId, AddCandidateNoteModel model)
    {
        model.Validate();

        var candidate = await TenantContext.Candidate.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == candidateId)
            .ThrowIfNotFoundAsync(nameof(AddNote));

        var note = new TenantDataContext.Entity.CandidateNote
        {
            CandidateId = candidateId,
            AuthorUserId = UserContextService.UserId,
            Body = model.Body.Trim(),
        };

        TenantContext.CandidateNote.Add(note);
        await TenantContext.SaveChangesAsync();

        // Decision 14: notes are not separately audited beyond what Update already covers.

        return note.ToModel();
    }

    public async Task<ListItemsModel<CandidateNoteModel>> GetNotes(Guid candidateId)
        => new ListItemsModel<CandidateNoteModel>
        {
            Items = await TenantContext.CandidateNote.AsNoTracking()
            .Where(x => x.CandidateId == candidateId)
            .OrderBy(x => x.CreatedTimestamp)
            .Select(x => x.ToModel())
            .ToListAsync()
        };

    /// <summary>
    /// TIER0-CHUNK8-SPEC.md §0 Decision 6: this deliberately does NOT read AuditEntry, despite
    /// FEATURES.md §4's table literally saying "Timeline is assembled from §3.2 + §3.8."
    /// AuditEntry sits behind the separate, more sensitive ViewAuditLog permission specifically
    /// so "who looked at this candidate and when" stays a narrower capability than "can view this
    /// candidate at all" — folding it into a ViewCandidates-gated profile endpoint would silently
    /// widen who can see audit data, and would make the timeline absurdly noisy (every
    /// View/ListView read logs a row). The audit trail stays exactly where Chunk 3 put it:
    /// GET /audit, ViewAuditLog-gated.
    /// </summary>
    public async Task<ListItemsModel<CandidateTimelineEventModel>> GetTimeline(Guid candidateId)
    {
        var candidate = await TenantContext.Candidate.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == candidateId)
            .ThrowIfNotFoundAsync(nameof(GetTimeline));

        var events = new List<CandidateTimelineEventModel>
        {
            new()
            {
                OccurredAt = candidate.CreatedTimestamp,
                EventType = CandidateTimelineEventTypeConstants.Created,
                Description = "Candidate created",
            },
        };

        var sourceHistory = await TenantContext.CandidateSourceHistory.AsNoTracking()
            .Where(x => x.CandidateId == candidateId)
            .Select(x => new { x.Source, x.ValidFrom })
            .ToListAsync();

        events.AddRange(sourceHistory.Select(x => new CandidateTimelineEventModel
        {
            OccurredAt = x.ValidFrom,
            EventType = CandidateTimelineEventTypeConstants.SourceChanged,
            Description = $"Source set to {x.Source ?? "(none)"}",
        }));

        var tickets = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.CandidateId == candidateId)
            .Select(x => new { x.Id, x.JobId, JobTitle = x.Job!.Title, JobIsConfidential = x.Job!.IsConfidential, x.BlockedReason, x.BlockedAt })
            .ToListAsync();

        var userId = UserContextService.UserId;
        var visibleTicketIds = new HashSet<Guid>();

        foreach (var ticket in tickets)
        {
            // Same 404-shaped confidentiality rule TicketService.GetHistory already uses — a
            // ticket on a job the caller can't see contributes nothing to the timeline, silently.
            if (ticket.JobIsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(userId, ticket.JobId))
                continue;

            visibleTicketIds.Add(ticket.Id);

            // Chunk 52c: a ticket that is blocked right now shows one event (clearing the block removes it).
            if (ticket.BlockedReason != null && ticket.BlockedAt != null)
                events.Add(new CandidateTimelineEventModel
                {
                    OccurredAt = ticket.BlockedAt.Value,
                    EventType = CandidateTimelineEventTypeConstants.TicketBlocked,
                    Description = $"Blocked on {ticket.JobTitle}: {ticket.BlockedReason}",
                    JobId = ticket.JobId,
                    JobTitle = ticket.JobTitle,
                    TicketId = ticket.Id,
                });

            var transitions = await TenantContext.TicketStageTransition.AsNoTracking()
                .Where(x => x.TicketId == ticket.Id && !x.WasSkipped)
                .Select(x => new { x.FromStageId, x.OccurredAt, ToStageName = x.ToStage!.Name })
                .ToListAsync();

            events.AddRange(transitions.Select(x => x.FromStageId == null
                ? new CandidateTimelineEventModel
                {
                    OccurredAt = x.OccurredAt,
                    EventType = CandidateTimelineEventTypeConstants.Applied,
                    Description = $"Applied to {ticket.JobTitle}",
                    JobId = ticket.JobId,
                    JobTitle = ticket.JobTitle,
                    TicketId = ticket.Id,
                }
                : new CandidateTimelineEventModel
                {
                    OccurredAt = x.OccurredAt,
                    EventType = CandidateTimelineEventTypeConstants.StageChanged,
                    Description = $"Moved to {x.ToStageName} on {ticket.JobTitle}",
                    JobId = ticket.JobId,
                    JobTitle = ticket.JobTitle,
                    TicketId = ticket.Id,
                }));
        }

        // Chunk 67a: a placement cancelled before it started or ended early, at the moment it was recorded (staff-only, like the stage events: same ticket visibility). Never a rate.
        var fellOff = await TenantContext.Assignment.AsNoTracking()
            .Where(x => x.CandidateId == candidateId && x.CancelledAt != null)
            .Select(x => new { x.TicketId, x.JobId, JobTitle = x.Job!.Title, x.Facility, x.Status, x.CancelledAt, x.CancelledBy, ReasonName = x.CancellationReason != null ? x.CancellationReason.Name : null })
            .ToListAsync();
        events.AddRange(fellOff.Where(x => visibleTicketIds.Contains(x.TicketId)).Select(x =>
        {
            var place = string.IsNullOrWhiteSpace(x.Facility) ? x.JobTitle : x.Facility.Trim();
            var what = Assignment.Utilities.AssignmentRules.FellOffBeforeStart(x.Status) ? "cancelled before start" : "ended early";
            var parts = new List<string> { $"Placement at {place} {what}" };
            if (x.CancelledBy is { } by)
                parts.Add(by.ToString());
            if (!string.IsNullOrWhiteSpace(x.ReasonName))
                parts.Add(x.ReasonName);

            return new CandidateTimelineEventModel
            {
                OccurredAt = x.CancelledAt!.Value,
                EventType = CandidateTimelineEventTypeConstants.AssignmentFellOff,
                Description = string.Join(" · ", parts),
                JobId = x.JobId,
                JobTitle = x.JobTitle,
                TicketId = x.TicketId,
            };
        }));

        return new ListItemsModel<CandidateTimelineEventModel> { Items = events.OrderBy(x => x.OccurredAt).ToList() };
    }

    public async Task<CandidateResumeUploadResultModel> UploadResume(Guid candidateId, UploadCandidateResumeModel model)
    {
        var entity = await TenantContext.Candidate
            .FirstOrDefaultAsync(x => x.Id == candidateId)
            .ThrowIfNotFoundAsync(nameof(UploadResume));

        var contentType = ContentTypeForExtension(model.FileExtension);
        var storageKey = await resumeStorageService.Store(model.FileBytes, contentType);

        // Independent of the store above (Decision 3) — a parse failure must never prevent the
        // store from having already succeeded.
        var parsedFields = await resumeParsingService.Parse(model.FileBytes, model.FileExtension);

        entity.ResumeUrl = storageKey;
        entity.ResumeFileName = model.FileName;

        await TenantContext.SaveChangesAsync();

        // This DOES audit — Decision 14's tags/notes carve-out doesn't apply here, since this
        // touches the same ResumeUrl/ResumeFileName fields Update would.
        await auditService.Log(AuditSubjectTypeConstants.Candidate, entity.Id, AuditActionConstants.Update,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        return new CandidateResumeUploadResultModel
        {
            Candidate = entity.ToModel(),
            ParsedFields = parsedFields,
        };
    }

    /// <summary>IResumeStorageService.Store wants a content-type string, but this method's
    /// caller (CandidateController.UploadResume) already validated the upload against
    /// ResumeUploadConstraints.AllowedContentTypes before calling here — this maps the file
    /// extension back to the matching content type for the storage sidecar, mirroring what the
    /// public upload path already records via file.ContentType directly.</summary>
    private static string ContentTypeForExtension(string fileExtension) => fileExtension.TrimStart('.').ToLowerInvariant() switch
    {
        "pdf" => "application/pdf",
        "doc" => "application/msword",
        "docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        _ => "application/octet-stream",
    };

    /// <summary>Cache-plus-log write for the Source dimension (TIER0-CHUNK4-SPEC.md §0/§5) —
    /// close the current open-ended history row (if any), open a new one, update the cache
    /// column, all in one SaveChanges. A no-op when the value hasn't actually changed.</summary>
    private async Task WriteSourceHistory(TenantDataContext.Entity.Candidate entity, string? source)
    {
        if (entity.Source == source)
            return;

        var occurredAt = DateTime.UtcNow;

        var currentHistory = await TenantContext.CandidateSourceHistory
            .FirstOrDefaultAsync(x => x.CandidateId == entity.Id && x.ValidTo == null);
        if (currentHistory != null)
            currentHistory.ValidTo = occurredAt;

        TenantContext.CandidateSourceHistory.Add(new TenantDataContext.Entity.CandidateSourceHistory
        {
            CandidateId = entity.Id,
            Source = source,
            ValidFrom = currentHistory == null ? entity.CreatedTimestamp : occurredAt,
            ValidTo = null,
        });

        entity.Source = source;

        await TenantContext.SaveChangesAsync();
    }

    /// <summary>TIER0-CHUNK14-SPEC.md §0 Decisions 3-5: a single tenant-wide EditCandidates check
    /// up front is sufficient here (no job-scoping exists for candidates today, unlike
    /// TicketService.BulkMoveStage's per-ticket job-scoped check) — enforced at the controller via
    /// [HasPermission(EditCandidates)], same as AddTag's own single-item endpoint, not
    /// re-implemented here. Reuses AddTag per candidate, catching and recording per-item failures
    /// so one bad candidate in a batch never blocks the others.</summary>
    public async Task<ListItemsModel<BulkActionResultModel>> BulkTag(BulkTagModel model)
    {
        model.Validate();

        if (model.CandidateIds.Count > BulkActionMaxItems)
        {
            throw new ArgumentException(
                $"{nameof(BulkTag)}: a batch may contain at most {BulkActionMaxItems} candidates (received {model.CandidateIds.Count}).");
        }

        var results = new List<BulkActionResultModel>();

        foreach (var candidateId in model.CandidateIds)
        {
            try
            {
                await AddTag(candidateId, new AddCandidateTagModel { Tag = model.Tag });
                results.Add(new BulkActionResultModel { TicketId = candidateId, Succeeded = true });
            }
            catch (Exception ex)
            {
                results.Add(new BulkActionResultModel { TicketId = candidateId, Succeeded = false, Error = ex.Message });
            }
        }

        return new ListItemsModel<BulkActionResultModel> { Items = results };
    }

    /// <summary>TIER0-CHUNK14-SPEC.md §0 Decisions 2/5/6 — imports plain Candidate rows into the
    /// talent pool (never a Ticket), fixed 5-column schema (FirstName,LastName,Email,Phone,Source),
    /// header row required. Parsing goes through CsvHelper (raw records via CsvReader.Parser.Record,
    /// not a mapped class) rather than a hand-rolled splitter — RFC4180 quoting, escaped quotes,
    /// and embedded commas/newlines all fall out of the library instead of being reimplemented.
    /// BadDataFound/MissingFieldFound are both no-ops here because malformed data is meant to
    /// surface as a per-row result (the fields.Length != 5 check below), never a parser exception
    /// that would abort reading the rest of the file. Rejects the whole request up front (no
    /// partial writes at all) when the row count exceeds CsvImportMaxRows; a malformed individual
    /// row (wrong column count, missing FirstName/LastName) is a per-row failure that does not
    /// block the rest of the file (Decision 5's partial-success shape).</summary>
    public async Task<ListItemsModel<CsvImportRowResultModel>> ImportCsv(Stream csvStream)
    {
        var csvConfig = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            MissingFieldFound = null,
            BadDataFound = null,
        };

        var dataRows = new List<string[]>();
        using (var reader = new StreamReader(csvStream))
        using (var csv = new CsvReader(reader, csvConfig))
        {
            if (!await csv.ReadAsync())
                return new ListItemsModel<CsvImportRowResultModel> { Items = [] };

            // First line is the required header row — never treated as data.
            csv.ReadHeader();

            while (await csv.ReadAsync())
            {
                var record = csv.Parser.Record;
                if (record == null || (record.Length == 1 && string.IsNullOrEmpty(record[0])))
                    continue; // blank line, same as the old IsNullOrEmpty(line) skip

                dataRows.Add(record);
            }
        }

        if (dataRows.Count > CsvImportMaxRows)
        {
            throw new ArgumentException(
                $"{nameof(ImportCsv)}: a CSV import may contain at most {CsvImportMaxRows} rows (received {dataRows.Count}).");
        }

        var results = new List<CsvImportRowResultModel>();

        for (var i = 0; i < dataRows.Count; i++)
        {
            var rowNumber = i + 2; // Row 1 is the header; the first data row is row 2.

            try
            {
                var fields = dataRows[i];

                if (fields.Length != 5)
                {
                    throw new FormatException(
                        $"Expected 5 columns (FirstName,LastName,Email,Phone,Source), found {fields.Length}.");
                }

                // Chunk 59c: the candidate export puts a single quote in front of a cell a spreadsheet would run as a formula (a phone number such as +1 555 0100); Unsanitize takes it off again so an exported file imports back unchanged.
                var firstName = CsvExportWriter.Unsanitize(fields[0]).Trim();
                var lastName = CsvExportWriter.Unsanitize(fields[1]).Trim();
                var email = CsvExportWriter.Unsanitize(fields[2]).Trim();
                var phone = CsvExportWriter.Unsanitize(fields[3]).Trim();
                var source = CsvExportWriter.Unsanitize(fields[4]).Trim();

                if (string.IsNullOrWhiteSpace(firstName))
                    throw new FormatException("FirstName is required.");
                if (string.IsNullOrWhiteSpace(lastName))
                    throw new FormatException("LastName is required.");

                var created = await Create(new CreateCandidateModel
                {
                    FirstName = firstName,
                    LastName = lastName,
                    Email = string.IsNullOrEmpty(email) ? null : email,
                    Phone = string.IsNullOrEmpty(phone) ? null : phone,
                    // Decision 2: a blank Source column defaults to "CSV Import".
                    Source = string.IsNullOrEmpty(source) ? "CSV Import" : source,
                });

                results.Add(new CsvImportRowResultModel { RowNumber = rowNumber, Succeeded = true, CandidateId = created.Id });
            }
            catch (Exception ex)
            {
                results.Add(new CsvImportRowResultModel { RowNumber = rowNumber, Succeeded = false, Error = ex.Message });
            }
        }

        return new ListItemsModel<CsvImportRowResultModel> { Items = results };
    }

    /// <summary>TIER0-CHUNK14-SPEC.md §0 Decisions 7-9 — creates a ticket-less Candidate in the
    /// talent pool via the existing Create (which itself calls WriteSourceHistory, Decision 8's
    /// "no direct-write path to Source" rule still holding), then sets ReferredByUserId directly
    /// (a bare Guid, no history/audit trail of its own, same style as the other bare UserAccount
    /// references this project already has). Source is unconditionally "Referral" — this action's
    /// model doesn't even expose a Source field, since that's the entire point of this specific
    /// endpoint (Decision 7). Note, when supplied, goes through the existing AddNote path rather
    /// than a new column — the implementer's documented choice from §4's own sketch comment.</summary>
    public async Task<CandidateModel> Refer(ReferCandidateModel model)
    {
        model.Validate();

        var created = await Create(new CreateCandidateModel
        {
            FirstName = model.FirstName,
            LastName = model.LastName,
            Email = model.Email,
            Phone = model.Phone,
            Source = "Referral",
        });

        var entity = await TenantContext.Candidate
            .FirstOrDefaultAsync(x => x.Id == created.Id)
            .ThrowIfNotFoundAsync(nameof(Refer));
        entity.ReferredByUserId = UserContextService.UserId;
        await TenantContext.SaveChangesAsync();

        if (!string.IsNullOrWhiteSpace(model.Note))
            await AddNote(created.Id, new AddCandidateNoteModel { Body = model.Note });

        return entity.ToModel();
    }
}
