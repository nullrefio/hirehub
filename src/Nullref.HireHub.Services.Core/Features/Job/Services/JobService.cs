using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Utilities;
using Nullref.HireHub.Services.Core.Features.Client.Utilities;
using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Job.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Job.Services;

public interface IJobService
{
    [QueryMethod]
    Task<ListItemsModel<JobModel>> List();

    /// <summary>The sample jobs of the first-run setup wizard (static data; see <see cref="JobTemplateCatalog"/>).</summary>
    [QueryMethod]
    Task<ListItemsModel<JobTemplateModel>> ListTemplates();

    [QueryMethod]
    Task<JobModel> Get(Guid id);
    [CommandMethod]
    Task<JobModel> Create(CreateJobModel model);

    /// <summary>Edits Title/Description/Location — the only Job fields with no purpose-built
    /// write path of their own. Everything else (IsOpen/IsPosted/RecruiterUserId/...) stays
    /// writable only through RecordEvent/SetRecruiter/etc. ManageJobs-gated, same as Create.
    /// TIER0-CHUNK6-SPEC.md added Description/Location with no existing way to set them after
    /// Create; this closes that gap rather than leaving them createonly.</summary>
    [CommandMethod]
    Task<JobModel> Update(Guid id, UpdateJobModel model);

    /// <summary>Creates a job the integration client <paramref name="clientId"/> owns (Chunk 46c,
    /// INTEGRATION-API-SPEC.md 6.2). Internal-caller-only (no CQRS attribute, like IsBlocklisted): only
    /// IntegrationJobService calls it, after it has resolved the client and the ordering rules. Writes the job, its
    /// Created event, the default recruiter (when given) and the lifecycle the push asks for in ONE save. The
    /// pipeline is the one handed in, else the tenant default; it is never taken from the push. Company posting
    /// rules are answered as 422 with their stable codes before anything is written.</summary>
    Task<JobModel> CreateFromIntegration(Guid clientId, IntegrationJobPush push, Guid? pipelineId, Guid? recruiterUserId,
        IReadOnlyCollection<(Guid UserId, JobRoleConstants Role)>? roleActors = null);

    /// <summary>The full replace of a client-owned job's client-owned fields plus its lifecycle (spec 6.2), in one
    /// save. Internal-caller-only. Never touches the pipeline, openings, hiring team, confidentiality, screener
    /// questions or recruiter. Status is applied only when it differs from the job's current status; a Posted event
    /// (re-snapshot) is recorded when the job becomes posted or a posting-relevant field changed.</summary>
    Task<JobModel> UpdateFromIntegration(Guid id, IntegrationJobPush push);

    /// <summary>Starts a batch of staged integration writes (<see cref="StageCreateFromIntegration"/> /
    /// <see cref="StageUpdateFromIntegration"/>): forgets the company policy read by the previous push, so the batch reads it
    /// once. Internal-caller-only.</summary>
    void BeginIntegrationBatch();

    /// <summary>The pipeline new integration jobs go into: the client's default when it has one, else the tenant's default
    /// (throws when the tenant has none). Resolved once per batch.</summary>
    Task<Guid> ResolveIntegrationPipelineId(Guid? pipelineId);

    /// <summary>Like <see cref="CreateFromIntegration"/> but only adds the job, its events, recruiter history and
    /// <paramref name="roleActors"/> to the change tracker and returns the new job's id: the caller saves once for a whole batch.
    /// A push the company rules refuse throws (coded 422) BEFORE anything is added. Internal-caller-only.</summary>
    Task<Guid> StageCreateFromIntegration(Guid clientId, IntegrationJobPush push, Guid pipelineId, Guid? recruiterUserId,
        IReadOnlyCollection<(Guid UserId, JobRoleConstants Role)>? roleActors = null);

    /// <summary>Like <see cref="UpdateFromIntegration"/> but only stages the change (the job must already be tracked, as when the
    /// caller loaded it) and takes the job's current status from the caller, so there is no query per job. The caller saves once for
    /// a whole batch. A push the company rules refuse throws (coded 422) BEFORE anything is changed. Internal-caller-only.</summary>
    Task StageUpdateFromIntegration(Guid id, IntegrationJobPush push, IntegrationJobStatusConstants currentStatus);

    /// <summary>Records a lifecycle event and updates IsOpen where the event implies it.
    /// Time-to-fill is measured from the Approved event, so these timestamps have to be captured
    /// when they happen — they cannot be reconstructed afterwards.</summary>
    [CommandMethod]
    Task<JobModel> RecordEvent(Guid id, RecordEventJobModel model);

    [QueryMethod]
    Task<ListItemsModel<JobEventModel>> GetHistory(Guid id);

    /// <summary>A Job's posting-content history, newest first (TIER0-CHUNK21-SPEC.md §0 Decision
    /// 17) — one row per Posted JobEvent, written by RecordEvent. ManageJobs-gated at the
    /// controller, matching GetHistory's own gate (wiring deferred to this chunk's later REST
    /// session — TIER0-CHUNK21-SPEC.md §14).</summary>
    [QueryMethod]
    Task<ListItemsModel<JobPostingSnapshotModel>> GetPostingHistory(Guid jobId);

    /// <summary>Everyone holding a role on this job (TIER0-CHUNK2-SPEC.md). ManageJobs-gated.</summary>
    [QueryMethod]
    Task<ListItemsModel<JobRoleActorModel>> ListActors(Guid jobId);

    /// <summary>Grants a role on this job. Idempotent on a duplicate (jobId, jobRole, userId) —
    /// returns the existing row rather than throwing, so a client retrying a flaky request
    /// doesn't get a duplicate-key error.</summary>
    [CommandMethod]
    Task<JobRoleActorModel> CreateActor(Guid jobId, CreateJobRoleActorModel model);

    [CommandMethod]
    Task DeleteActor(Guid jobId, DeleteActorJobModel model);

    /// <summary>Writes an effective-dated JobRecruiterHistory row and updates the
    /// Job.RecruiterUserId cache in the same SaveChanges (TIER0-CHUNK4-SPEC.md §3.5). A no-op
    /// (writes nothing) when recruiterUserId already equals the current value.</summary>
    [CommandMethod]
    Task<JobModel> SetRecruiter(Guid jobId, SetJobRecruiterModel model);

    [QueryMethod]
    Task<ListItemsModel<JobRecruiterHistoryModel>> GetRecruiterHistory(Guid jobId);

    /// <summary>Every Opening on this job (TIER0-CHUNK4-SPEC.md §3.4). ManageJobs-gated.</summary>
    [QueryMethod]
    Task<ListItemsModel<OpeningModel>> ListOpenings(Guid jobId);

    /// <summary>Creates a new, Pending Opening with a service-generated, unique OpeningCode.</summary>
    [CommandMethod]
    Task<OpeningModel> CreateOpening(Guid jobId, CreateOpeningModel model);

    /// <summary>Approves an Opening — sets ApprovalStatus, ApprovedAt, ApprovedByUserId, and
    /// OpenedAt (no separate "open" step this chunk — approval is what makes an Opening
    /// available; the Job's own Posted/Opened lifecycle, already tracked via JobEvent, is what
    /// actually exposes it externally). ApproveOpenings-gated.</summary>
    [CommandMethod]
    Task<OpeningModel> ApproveOpening(Guid jobId, ApproveOpeningJobModel model);

    /// <summary>Rejects an Opening — sets ApprovalStatus and CloseReason; leaves ClosedAt/
    /// OpenedAt unset, since a rejected Opening never entered the open-for-candidates window.
    /// ApproveOpenings-gated.</summary>
    [CommandMethod]
    Task<OpeningModel> RejectOpening(Guid jobId, RejectOpeningModel model);

    /// <summary>Manually closes an Opening (e.g. "no longer needed") — distinct from the
    /// automatic close TicketService.MoveStage performs on a hire. ManageJobs-gated.</summary>
    [CommandMethod]
    Task<OpeningModel> CloseOpening(Guid jobId, CloseOpeningModel model);
}

[ScopedLifetime]
public class JobService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService)
    : ServiceBase(serviceConfiguration), IJobService
{
    public Task<ListItemsModel<JobTemplateModel>> ListTemplates()
        => Task.FromResult(new ListItemsModel<JobTemplateModel> { Items = JobTemplateCatalog.All.ToList() });

    public async Task<ListItemsModel<JobModel>> List()
    {
        var userId = UserContextService.UserId;

        // Confidentiality only — List itself stays behind the plain tenant-wide [HasPermission]
        // on the controller (TIER0-CHUNK2-SPEC.md §7), so every caller reaching this method
        // already has ordinary view access. What's left to filter is which CONFIDENTIAL jobs
        // they may additionally see.
        var canViewConfidential = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs);
        var grantedJobIds = canViewConfidential ? null : await jobAuthorizationService.GetJobIdsWithActorGrant(userId);

        var jobs = await TenantContext.Job.AsNoTracking().Include(x => x.IntegrationClient).Include(x => x.ClientFacility!.Client).OrderBy(x => x.Title).ToListAsync();

        return new ListItemsModel<JobModel>
        {
            Items = jobs
            .Where(x => !x.IsConfidential || canViewConfidential || grantedJobIds!.Contains(x.Id))
            .Select(x => x.ToModel())
            .ToList()
        };
    }

    public async Task<JobModel> Get(Guid id)
    {
        var entity = await TenantContext.Job.AsNoTracking().Include(x => x.IntegrationClient).Include(x => x.ClientFacility!.Client).FirstOrDefaultAsync(x => x.Id == id);

        // Default-deny confidentiality: a confidential job with no grant 404s, same as a job
        // that doesn't exist — its existence is itself something to hide (TIER0-CHUNK2-SPEC.md
        // §7). Permission on the underlying resource (ViewKanbanBoard) was already checked at
        // the controller via [HasJobPermission]; this is the layered-on-top confidentiality
        // check that method deliberately does not fold in.
        if (entity != null && entity.IsConfidential
            && !await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, entity.Id))
        {
            entity = null;
        }

        return entity.ThrowIfNotFound(nameof(Get)).ToModel();
    }

    public async Task<JobModel> Create(CreateJobModel model)
    {
        // CONVENTIONS.md A5: invalid input never reaches the rest of the method body. This was
        // previously missing here (TIER0-CHUNK23-SPEC.md Session 1 finding) — Update already
        // called model.Validate() but Create never did, so CreateJobModel's own Validate()
        // override (base-class annotations included) had no effect on this path. Fixed here,
        // the same class of gap CompanyService.Create's own RetentionPurgeEnabled-omission bug
        // was (TIER0-CHUNK22-SPEC.md Session 0), and load-bearing for this chunk's own
        // all-four-or-none compensation-range rule (Decision 6) to actually be enforced on
        // Create.
        model.Validate();

        // Job.PipelineId is required: a job with no pipeline has no board columns and cannot
        // accept a ticket. Fall back to the tenant's default, which TenantSeedDataService seeds.
        var pipelineId = model.PipelineId.GetValueOrDefault();
        if (pipelineId == Guid.Empty)
        {
            pipelineId = await TenantContext.Pipeline.AsNoTracking()
                .Where(x => x.IsDefault)
                .Select(x => x.Id)
                .FirstOrDefaultAsync();

            if (pipelineId == Guid.Empty)
                throw new InvalidOperationException($"{nameof(Create)}: this tenant has no default pipeline.");
        }
        else if (!await TenantContext.Pipeline.AsNoTracking().AnyAsync(x => x.Id == pipelineId))
        {
            throw new ArgumentException($"{nameof(Create)}: pipeline {pipelineId} does not exist.");
        }

        // Blank means "not from a foreign system". A set value is unique per tenant (filtered
        // unique index on Job.ExternalId is the backstop); checked here for a readable error.
        var externalId = string.IsNullOrWhiteSpace(model.ExternalId) ? null : model.ExternalId.Trim();
        if (externalId != null && await TenantContext.Job.AsNoTracking().AnyAsync(x => x.ExternalId == externalId))
            throw new InvalidOperationException($"{nameof(Create)}: a Job with ExternalId '{externalId}' already exists.");

        // Chunk 57a: a facility record wins over the text; either way the text carries the facility's name.
        var facility = await FacilityLookup.RequireUsable(TenantContext, model.FacilityId, null);

        var entity = new TenantDataContext.Entity.Job
        {
            Title = model.Title,
            PipelineId = pipelineId,
            IsConfidential = model.IsConfidential,
            Description = model.Description,
            Location = model.Location,
            CompensationMin = model.CompensationMin,
            CompensationMax = model.CompensationMax,
            CompensationCurrency = model.CompensationCurrency,
            CompensationPeriod = model.CompensationPeriod,
            ExternalId = externalId,
            Specialty = model.Specialty,
            Facility = facility?.Name ?? model.Facility,
            FacilityId = facility?.Id,
            ClientFacility = facility,
            Summary = model.Summary,
            EmploymentType = model.EmploymentType,
            StartDate = model.StartDate,
            DurationWeeks = model.DurationWeeks,
            Shift = model.Shift,
            Color = BoardColorPalette.Normalize(model.Color),
        };
        TenantContext.Job.Add(entity);

        TenantContext.JobEvent.Add(new TenantDataContext.Entity.JobEvent
        {
            JobId = entity.Id,
            EventType = JobEventTypeConstants.Created,
            OccurredAt = DateTime.UtcNow,
            ActorUserId = UserContextService.UserId,
        });

        // Operationalises "owning recruiter" (FEATURES.md §3.6): the person who opens a req is
        // that req's Recruiter actor until someone changes it. Skipped for a system/seed-context
        // call with no caller (UserId == Guid.Empty) rather than inserting a nonsense grant.
        if (UserContextService.UserId != Guid.Empty)
        {
            TenantContext.JobRoleActor.Add(new TenantDataContext.Entity.JobRoleActor
            {
                JobId = entity.Id,
                JobRole = JobRoleConstants.Recruiter,
                UserId = UserContextService.UserId,
            });
        }

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task<JobModel> Update(Guid id, UpdateJobModel model)
    {
        model.Validate();

        var entity = await TenantContext.Job
            .Include(x => x.ClientFacility!.Client)
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(Update));

        ThrowIfManagedByIntegration(entity);

        // Chunk 57a: null leaves the facility alone; ClearFacility removes it; an id sets both the record and the text.
        if (model.FacilityId.HasValue)
        {
            var facility = (await FacilityLookup.RequireUsable(TenantContext, model.FacilityId, entity.FacilityId))!;
            entity.FacilityId = facility.Id;
            entity.ClientFacility = facility;
            entity.Facility = facility.Name;
        }
        else if (model.ClearFacility)
        {
            entity.FacilityId = null;
            entity.ClientFacility = null;
            entity.Facility = null;
        }

        entity.Title = model.Title;
        entity.Description = model.Description;
        entity.Location = model.Location;
        entity.CompensationMin = model.CompensationMin;
        entity.CompensationMax = model.CompensationMax;
        entity.CompensationCurrency = model.CompensationCurrency;
        entity.CompensationPeriod = model.CompensationPeriod;
        entity.Color = BoardColorPalette.Normalize(model.Color);

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    /// <summary>The staff-side guard of Chunk 46c: the client-owned fields of a job an integration client owns are
    /// read-only in HireHub, because the client's next push would overwrite them. 409 with a stable code, so the
    /// job form (which already shows the fields read-only) and any other caller can tell why.</summary>
    private static void ThrowIfManagedByIntegration(TenantDataContext.Entity.Job entity)
    {
        if (entity.IntegrationClientId.HasValue)
        {
            throw new ConflictException("job_managed_by_integration",
                "This job is managed by an integration client: its content, status and posting are set by the client's pushes and cannot be edited here.");
        }
    }

    public async Task<JobModel> CreateFromIntegration(Guid clientId, IntegrationJobPush push, Guid? pipelineId, Guid? recruiterUserId,
        IReadOnlyCollection<(Guid UserId, JobRoleConstants Role)>? roleActors = null)
    {
        _pushCompany = null;

        var entity = await StageIntegrationCreate(clientId, push, await ResolveIntegrationPipelineId(pipelineId), recruiterUserId, roleActors);

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public void BeginIntegrationBatch() => _pushCompany = null;

    public async Task<Guid> ResolveIntegrationPipelineId(Guid? pipelineId)
    {
        var resolvedPipelineId = pipelineId.GetValueOrDefault();
        if (resolvedPipelineId == Guid.Empty)
        {
            resolvedPipelineId = await TenantContext.Pipeline.AsNoTracking()
                .Where(x => x.IsDefault)
                .Select(x => x.Id)
                .FirstOrDefaultAsync();

            if (resolvedPipelineId == Guid.Empty)
                throw new InvalidOperationException($"{nameof(CreateFromIntegration)}: this tenant has no default pipeline.");
        }

        return resolvedPipelineId;
    }

    public async Task<Guid> StageCreateFromIntegration(Guid clientId, IntegrationJobPush push, Guid pipelineId, Guid? recruiterUserId,
        IReadOnlyCollection<(Guid UserId, JobRoleConstants Role)>? roleActors = null)
        => (await StageIntegrationCreate(clientId, push, pipelineId, recruiterUserId, roleActors)).Id;

    /// <summary>Everything <see cref="CreateFromIntegration"/> does except the save: the company rules first (a refused push
    /// adds nothing to the change tracker), then the job, its Created event, its recruiter history and hiring-team rows, and
    /// the lifecycle events of the pushed status.</summary>
    private async Task<TenantDataContext.Entity.Job> StageIntegrationCreate(Guid clientId, IntegrationJobPush push, Guid resolvedPipelineId, Guid? recruiterUserId,
        IReadOnlyCollection<(Guid UserId, JobRoleConstants Role)>? roleActors)
    {
        // A new job that is Open is Opened; nothing can have an Opening yet, so a tenant that requires one refuses it.
        await EnforceIntegrationPushRules(push, existingJobId: null,
            willRecordOpened: push.Status == IntegrationJobStatusConstants.Open,
            willRecordPosted: push.WantsPosted);

        var occurredAt = DateTime.UtcNow;
        var entity = new TenantDataContext.Entity.Job
        {
            PipelineId = resolvedPipelineId,
            IsConfidential = false,
            IntegrationClientId = clientId,
            ExternalId = push.ExternalId,
        };
        var facility = await FacilityLookup.ResolveOrCreate(TenantContext, push.Facility, push.FacilityExternalId);
        ApplyIntegrationContent(entity, push, facility);
        TenantContext.Job.Add(entity);

        // The hiring-team rows of a brand-new job ride in the same save (the caller de-duplicates them): no per-row
        // existence check or save, which is what CreateActor does for a job that may already have the row.
        foreach (var (userId, role) in roleActors ?? [])
            TenantContext.JobRoleActor.Add(new TenantDataContext.Entity.JobRoleActor { JobId = entity.Id, JobRole = role, UserId = userId });

        TenantContext.JobEvent.Add(new TenantDataContext.Entity.JobEvent
        {
            JobId = entity.Id,
            EventType = JobEventTypeConstants.Created,
            OccurredAt = occurredAt,
            ActorUserId = null,
            Note = $"Pushed by {push.ClientName}",
        });

        // Same cache-plus-log write SetRecruiter does, in this save (a brand-new job has no history row to close).
        if (recruiterUserId.HasValue)
        {
            TenantContext.JobRecruiterHistory.Add(new TenantDataContext.Entity.JobRecruiterHistory
            {
                JobId = entity.Id,
                RecruiterUserId = recruiterUserId,
                ValidFrom = occurredAt,
                ValidTo = null,
            });
            entity.RecruiterUserId = recruiterUserId;
        }

        await ApplyIntegrationLifecycle(entity, push, currentStatus: null, contentChanged: false);
        return entity;
    }

    public async Task<JobModel> UpdateFromIntegration(Guid id, IntegrationJobPush push)
    {
        _pushCompany = null;

        var entity = await TenantContext.Job
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(UpdateFromIntegration));

        var currentStatus = await IntegrationJobStatusResolver.Load(TenantContext, id);
        await StageIntegrationUpdate(entity, push, currentStatus);

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task StageUpdateFromIntegration(Guid id, IntegrationJobPush push, IntegrationJobStatusConstants currentStatus)
    {
        // The batch loaded the job into the change tracker already, so this is a lookup there, not a query.
        var entity = await TenantContext.Job.FindAsync(id).AsTask()
            .ThrowIfNotFoundAsync(nameof(StageUpdateFromIntegration));

        await StageIntegrationUpdate(entity, push, currentStatus);
    }

    /// <summary>Everything <see cref="UpdateFromIntegration"/> does except the save (rules first, then the content and the
    /// lifecycle events), for a job the caller already loaded and whose current status it already knows.</summary>
    private async Task StageIntegrationUpdate(TenantDataContext.Entity.Job entity, IntegrationJobPush push, IntegrationJobStatusConstants currentStatus)
    {
        if (!entity.IntegrationClientId.HasValue)
            throw new InvalidOperationException($"{nameof(UpdateFromIntegration)}: job {entity.Id} is not owned by an integration client.");

        // Only a move INTO Open from another status records Opened/Reopened, so the openings gate (Opened only, like
        // RecordEvent) is never hit by an update: a job already exists and is Reopened.
        // Read-only lookup first: nothing may touch the change tracker until the company rules below have accepted the push.
        var knownFacility = await FacilityLookup.Find(TenantContext, push.Facility, push.FacilityExternalId);
        var contentChanged = entity.Title != push.Title
            || entity.Description != push.Description
            || entity.Location != push.Location
            || entity.CompensationMin != push.CompensationMin
            || entity.CompensationMax != push.CompensationMax
            || entity.CompensationCurrency != push.CompensationCurrency
            || entity.CompensationPeriod != push.CompensationPeriod
            || entity.Facility != (knownFacility?.Name ?? push.Facility);

        // Over-approximates when the job is coming back to Open (Reopened may restore IsPosted from history, in which
        // case ApplyIntegrationLifecycle records no Posted event): refusing then is the safe side of the company rule.
        var willRecordPosted = push.WantsPosted
            && (contentChanged || currentStatus != IntegrationJobStatusConstants.Open || !entity.IsPosted);
        await EnforceIntegrationPushRules(push, existingJobId: entity.Id, willRecordOpened: false, willRecordPosted: willRecordPosted);

        var facility = await FacilityLookup.ResolveOrCreate(TenantContext, push.Facility, push.FacilityExternalId);
        ApplyIntegrationContent(entity, push, facility);
        await ApplyIntegrationLifecycle(entity, push, currentStatus, contentChanged);
    }

    /// <summary>The company rules a push must satisfy, answered BEFORE anything is written so a refused push leaves no
    /// trace: <c>compensation_required_for_posting</c> when a Posted event will be recorded and the tenant requires a
    /// full range, <c>openings_required</c> when an Opened event will be recorded and the tenant requires an approved
    /// Opening (the same two gates ApplyEvent applies, but as coded 422s).</summary>
    private async Task EnforceIntegrationPushRules(IntegrationJobPush push, Guid? existingJobId, bool willRecordOpened, bool willRecordPosted)
    {
        if (!willRecordOpened && !willRecordPosted)
            return;

        var company = await PushCompany();

        if (willRecordPosted && company?.RequireCompensationRangeForPosting == true && !push.HasFullCompensationRange)
        {
            throw new CodedUnprocessableException("compensation_required_for_posting",
                "This company requires a full compensation range (min, max, currency and period) before a job can be posted to the career site.");
        }

        if (willRecordOpened && company?.RequireOpeningsForJobs == true)
        {
            var hasApprovedOpening = existingJobId.HasValue && await TenantContext.Opening.AsNoTracking()
                .AnyAsync(x => x.JobId == existingJobId.Value && x.ApprovalStatus == OpeningApprovalStatusConstants.Approved);

            if (!hasApprovedOpening)
            {
                throw new CodedUnprocessableException("openings_required",
                    "This company requires an approved opening before a job can be opened. A recruiter creates openings in HireHub; push the job as OnHold until then.");
            }
        }
    }

    /// <summary>A full replace of the client-owned fields. A field the push left out is null and clears the value.
    /// SourceUpdatedAt is kept when the push omits it.</summary>
    private static void ApplyIntegrationContent(TenantDataContext.Entity.Job entity, IntegrationJobPush push, FacilityResolution? facility)
    {
        entity.Title = push.Title;
        entity.Summary = push.Summary;
        entity.Description = push.Description;
        entity.Location = push.Location;
        entity.Specialty = push.Specialty;
        // Chunk 57a: a bare facility string is resolved to (or creates) a facility record; the text then carries the record's name.
        // A push with neither a name nor an external id clears both, like every other field it leaves out.
        entity.FacilityId = facility?.FacilityId;
        entity.Facility = facility?.Name ?? push.Facility;
        entity.EmploymentType = push.EmploymentType;
        entity.StartDate = push.StartDate;
        entity.DurationWeeks = push.DurationWeeks;
        entity.Shift = push.Shift;
        entity.CompensationMin = push.CompensationMin;
        entity.CompensationMax = push.CompensationMax;
        entity.CompensationCurrency = push.CompensationCurrency;
        entity.CompensationPeriod = push.CompensationPeriod;
        entity.ExternalUrl = push.ExternalUrl;
        if (push.SourceUpdatedAt.HasValue)
            entity.SourceUpdatedAt = push.SourceUpdatedAt;
    }

    /// <summary>Applies the status the client asked for (only when it differs from <paramref name="currentStatus"/>;
    /// null = a brand-new job) and then the posting state, all in memory for the caller's single save. Open records
    /// Opened for a new job and Reopened after any other status. The job is publicly visible only when Open AND the
    /// client asked for the career site: then a Posted event (with its posting snapshot) is recorded when the job is
    /// not yet posted or a posting-relevant field changed; otherwise a still-posted job is unposted directly, because
    /// no JobEvent type means "unposted" (the Closed/OnHold/... events already clear it).</summary>
    private async Task ApplyIntegrationLifecycle(TenantDataContext.Entity.Job entity, IntegrationJobPush push, IntegrationJobStatusConstants? currentStatus, bool contentChanged)
    {
        if (currentStatus != push.Status)
        {
            var eventType = push.Status switch
            {
                IntegrationJobStatusConstants.Open => currentStatus == null ? JobEventTypeConstants.Opened : JobEventTypeConstants.Reopened,
                IntegrationJobStatusConstants.OnHold => JobEventTypeConstants.OnHold,
                IntegrationJobStatusConstants.Closed => JobEventTypeConstants.Closed,
                IntegrationJobStatusConstants.Filled => JobEventTypeConstants.Filled,
                _ => JobEventTypeConstants.Cancelled,
            };
            await ApplyEvent(entity, eventType, $"Set by {push.ClientName}", pushScope: true);
        }

        if (push.WantsPosted)
        {
            if (!entity.IsPosted || contentChanged)
                await ApplyEvent(entity, JobEventTypeConstants.Posted, $"Set by {push.ClientName}", pushScope: true);
        }
        else if (entity.IsPosted)
        {
            entity.IsPosted = false;
        }
    }

    public async Task<JobModel> RecordEvent(Guid id, RecordEventJobModel model)
    {
        var eventType = model.EventType;

        var entity = await TenantContext.Job
            .FirstOrDefaultAsync(x => x.Id == id)
            .ThrowIfNotFoundAsync(nameof(RecordEvent));

        // Chunk 46c: on a client-owned job the status and the posting flag belong to the client (its next push would
        // overwrite them). Approved (the start of time-to-fill) and Created stay staff-writable.
        if (entity.IntegrationClientId.HasValue && eventType != JobEventTypeConstants.Approved && eventType != JobEventTypeConstants.Created)
            ThrowIfManagedByIntegration(entity);

        await ApplyEvent(entity, eventType, model.Note);

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    /// <summary>Everything RecordEvent does except loading the job and saving: the tenant-rule gates (openings for
    /// Opened, a full compensation range for Posted; both throw InvalidOperationException), the JobEvent row, and
    /// the IsOpen / IsPosted / PostedAt updates with the posting snapshot. Split out in Chunk 46c so the integration
    /// paths can apply several events (status, then Posted) and the field changes in ONE SaveChanges.</summary>
    // The tenant's Company row as read ONCE for a whole integration push (rules check, Opened gate and Posted gate would
    // otherwise each query it). Reset at the start of every push so a long-lived scope never serves a stale policy.
    private Task<TenantDataContext.Entity.Company?>? _pushCompany;

    private Task<TenantDataContext.Entity.Company?> PushCompany()
        => _pushCompany ??= TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();

    private async Task ApplyEvent(TenantDataContext.Entity.Job entity, JobEventTypeConstants eventType, string? note, bool pushScope = false)
    {
        // TIER0-CHUNK4-SPEC.md §0/§7: a tenant can require at least one Approved Opening before
        // a Job goes live for candidates. Default false — zero behaviour change until a tenant
        // opts in.
        if (eventType == JobEventTypeConstants.Opened)
        {
            var company = pushScope ? await PushCompany() : await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
            if (company?.RequireOpeningsForJobs == true)
            {
                var hasApprovedOpening = await TenantContext.Opening.AsNoTracking()
                    .AnyAsync(x => x.JobId == entity.Id && x.ApprovalStatus == OpeningApprovalStatusConstants.Approved);

                if (!hasApprovedOpening)
                {
                    throw new InvalidOperationException(
                        $"{nameof(RecordEvent)}: this tenant requires an approved Opening before a Job can be opened, and Job {entity.Id} has none.");
                }
            }
        }

        TenantContext.JobEvent.Add(new TenantDataContext.Entity.JobEvent
        {
            JobId = entity.Id,
            EventType = eventType,
            OccurredAt = DateTime.UtcNow,
            // Null (not Guid.Empty) for a caller with no user: the IntegrationApi's machine writes.
            ActorUserId = UserContextService.UserId == Guid.Empty ? null : UserContextService.UserId,
            Note = note,
        });

        entity.IsOpen = eventType switch
        {
            JobEventTypeConstants.Opened or JobEventTypeConstants.Reopened or JobEventTypeConstants.Approved => true,
            JobEventTypeConstants.Closed or JobEventTypeConstants.Cancelled or JobEventTypeConstants.Filled => false,
            _ => entity.IsOpen,
        };

        // TIER0-CHUNK6-SPEC.md §5, revised 2026-09-27 (Chunk 38): independent of IsOpen above —
        // Opened does not imply Posted (a tenant can open a req for internal candidates only,
        // never publishing it), but taking a job down (Closed/Cancelled/Filled) or putting it
        // OnHold always takes it off the career site too. Reopened does NOT unconditionally
        // restore IsPosted (Opened/Reopened never implicitly imply Posted, same principle as
        // Opened above) — it restores IsPosted only if the job's most recent posting-affecting
        // event was actually Posted, so a job that was never posted before going OnHold, or one
        // that was Cancelled/Closed/Filled at some point after its last Posted, stays unposted on
        // Reopened. Deliberately separate statements, not folded into the IsOpen switch above:
        // the case lists don't line up between the two flags (OnHold, for instance, affects only
        // IsPosted, never IsOpen).
        if (eventType == JobEventTypeConstants.Posted)
        {
            // TIER0-CHUNK23-SPEC.md §0 Decision 4 — the one tenant-operated pay-transparency
            // enforcement mechanism this codebase provides. No automated jurisdiction check exists
            // (Decisions 1-3); this is a deliberate tenant opt-in, mirroring
            // RequireOpeningsForJobs/RequireOpeningsForHires's own exact shape above. This is also
            // an independent, service-level guard against a partial range reaching Posted — the
            // model layer (CreateJobModel/UpdateJobModel.Validate) should already make a partial
            // range unreachable, but this check does not rely on that alone.
            var company = pushScope ? await PushCompany() : await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
            if (company?.RequireCompensationRangeForPosting == true)
            {
                var hasFullRange = entity.CompensationMin.HasValue && entity.CompensationMax.HasValue
                    && entity.CompensationCurrency != null && entity.CompensationPeriod.HasValue;

                if (!hasFullRange)
                {
                    throw new InvalidOperationException(
                        $"{nameof(RecordEvent)}: this tenant requires a full compensation range before a Job can be posted, and Job {entity.Id} has none.");
                }
            }

            entity.IsPosted = true;
            entity.PostedAt = DateTime.UtcNow;

            // TIER0-CHUNK21-SPEC.md §0 Decision 17 — "the job posting as it appeared" (FEATURES.md
            // §8.2), captured at the one moment it actually went live to candidates. Written once
            // per Posted event (including a re-post after edits), never on a plain content edit.
            // TIER0-CHUNK23-SPEC.md §0 Decision 12 extends this capture to the compensation range
            // — a future pay-equity charge asking "what range did this posting advertise on this
            // date" needs this snapshot to answer, same reasoning as Title/Description/Location.
            TenantContext.JobPostingSnapshot.Add(new TenantDataContext.Entity.JobPostingSnapshot
            {
                JobId = entity.Id,
                Title = entity.Title,
                Description = entity.Description,
                Location = entity.Location,
                CompensationMin = entity.CompensationMin,
                CompensationMax = entity.CompensationMax,
                CompensationCurrency = entity.CompensationCurrency,
                CompensationPeriod = entity.CompensationPeriod,
            });
        }
        else if (eventType is JobEventTypeConstants.Closed or JobEventTypeConstants.Cancelled or JobEventTypeConstants.Filled or JobEventTypeConstants.OnHold)
        {
            entity.IsPosted = false;
        }
        else if (eventType == JobEventTypeConstants.Reopened)
        {
            // The JobEvent for this Reopened call was already added to the change tracker above
            // but not yet saved, so this query (translated to SQL against the database) does not
            // see it — it only ever sees prior, already-persisted events, which is exactly what's
            // wanted here (Reopened itself is not one of the four types being searched for anyway).
            var lastPostingAffectingEvent = await TenantContext.JobEvent.AsNoTracking()
                .Where(x => x.JobId == entity.Id && (
                    x.EventType == JobEventTypeConstants.Posted
                    || x.EventType == JobEventTypeConstants.Closed
                    || x.EventType == JobEventTypeConstants.Cancelled
                    || x.EventType == JobEventTypeConstants.Filled))
                .OrderByDescending(x => x.OccurredAt)
                .FirstOrDefaultAsync();

            entity.IsPosted = lastPostingAffectingEvent?.EventType == JobEventTypeConstants.Posted;
        }
    }

    public async Task<ListItemsModel<JobEventModel>> GetHistory(Guid id)
        => new ListItemsModel<JobEventModel>
        {
            Items = await TenantContext.JobEvent.AsNoTracking()
            .Where(x => x.JobId == id)
            .OrderBy(x => x.OccurredAt)
            .ThenBy(x => x.CreatedTimestamp)
            .Select(x => new JobEventModel
            {
                Id = x.Id,
                EventType = x.EventType,
                OccurredAt = x.OccurredAt,
                ActorUserId = x.ActorUserId,
                Note = x.Note,
            })
            .ToListAsync()
        };

    public async Task<ListItemsModel<JobPostingSnapshotModel>> GetPostingHistory(Guid jobId)
        => new ListItemsModel<JobPostingSnapshotModel>
        {
            Items = await TenantContext.JobPostingSnapshot.AsNoTracking()
            .Where(x => x.JobId == jobId)
            .OrderByDescending(x => x.CapturedAt)
            .Select(x => x.ToModel())
            .ToListAsync()
        };

    public async Task<ListItemsModel<JobRoleActorModel>> ListActors(Guid jobId)
        => new ListItemsModel<JobRoleActorModel>
        {
            Items = await TenantContext.JobRoleActor.AsNoTracking()
            .Where(x => x.JobId == jobId)
            .Select(x => new JobRoleActorModel { Id = x.Id, JobId = x.JobId, JobRole = x.JobRole, UserId = x.UserId })
            .ToListAsync()
        };

    public async Task<JobRoleActorModel> CreateActor(Guid jobId, CreateJobRoleActorModel model)
    {
        var existing = await TenantContext.JobRoleActor.AsNoTracking()
            .FirstOrDefaultAsync(x => x.JobId == jobId && x.JobRole == model.JobRole && x.UserId == model.UserId);

        if (existing != null)
            return new JobRoleActorModel { Id = existing.Id, JobId = existing.JobId, JobRole = existing.JobRole, UserId = existing.UserId };

        var entity = new TenantDataContext.Entity.JobRoleActor { JobId = jobId, JobRole = model.JobRole, UserId = model.UserId };
        TenantContext.JobRoleActor.Add(entity);
        await TenantContext.SaveChangesAsync();

        return new JobRoleActorModel { Id = entity.Id, JobId = entity.JobId, JobRole = entity.JobRole, UserId = entity.UserId };
    }

    public async Task DeleteActor(Guid jobId, DeleteActorJobModel model)
    {
        var entity = await TenantContext.JobRoleActor
            .FirstOrDefaultAsync(x => x.Id == model.ActorId && x.JobId == jobId)
            .ThrowIfNotFoundAsync(nameof(DeleteActor));

        TenantContext.JobRoleActor.Remove(entity);
        await TenantContext.SaveChangesAsync();
    }

    /// <summary>Cache-plus-log write for the RecruiterUserId dimension (TIER0-CHUNK4-SPEC.md
    /// §0/§5) — same shape TicketService.MoveStage already uses for
    /// Ticket.CurrentStageId/TicketStageTransition: close the current open-ended history row (if
    /// any), open a new one, update the cache column, all in one SaveChanges. A no-op when the
    /// value hasn't actually changed — this must not fire on every PUT regardless of content.</summary>
    public async Task<JobModel> SetRecruiter(Guid jobId, SetJobRecruiterModel model)
    {
        var recruiterUserId = model.RecruiterUserId;

        var entity = await TenantContext.Job
            .FirstOrDefaultAsync(x => x.Id == jobId)
            .ThrowIfNotFoundAsync(nameof(SetRecruiter));

        if (entity.RecruiterUserId == recruiterUserId)
            return entity.ToModel();

        var occurredAt = DateTime.UtcNow;

        var currentHistory = await TenantContext.JobRecruiterHistory
            .FirstOrDefaultAsync(x => x.JobId == jobId && x.ValidTo == null);
        if (currentHistory != null)
            currentHistory.ValidTo = occurredAt;

        TenantContext.JobRecruiterHistory.Add(new TenantDataContext.Entity.JobRecruiterHistory
        {
            JobId = jobId,
            RecruiterUserId = recruiterUserId,
            ValidFrom = currentHistory == null ? entity.CreatedTimestamp : occurredAt,
            ValidTo = null,
        });

        entity.RecruiterUserId = recruiterUserId;

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task<ListItemsModel<JobRecruiterHistoryModel>> GetRecruiterHistory(Guid jobId)
        => new ListItemsModel<JobRecruiterHistoryModel>
        {
            Items = await TenantContext.JobRecruiterHistory.AsNoTracking()
            .Where(x => x.JobId == jobId)
            .OrderByDescending(x => x.ValidFrom)
            .Select(x => x.ToModel())
            .ToListAsync()
        };

    public async Task<ListItemsModel<OpeningModel>> ListOpenings(Guid jobId)
        => new ListItemsModel<OpeningModel>
        {
            Items = await TenantContext.Opening.AsNoTracking()
            .Where(x => x.JobId == jobId)
            .OrderBy(x => x.OpeningCode)
            .Select(x => x.ToModel())
            .ToListAsync()
        };

    public async Task<OpeningModel> CreateOpening(Guid jobId, CreateOpeningModel model)
    {
        await TenantContext.Job.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == jobId)
            .ThrowIfNotFoundAsync(nameof(CreateOpening));

        // Service-generated, unique per tenant schema. No advisory-lock serialization, unlike
        // AuditEntry's SequenceNumber — a collision under a rare concurrent-create race is a
        // retryable unique-constraint violation, not a broken evidentiary chain (TIER0-CHUNK4-SPEC.md §0).
        var n = await TenantContext.Opening.CountAsync() + 1;
        var entity = new TenantDataContext.Entity.Opening
        {
            JobId = jobId,
            OpeningCode = $"OPN-{n}",
            ApprovalStatus = OpeningApprovalStatusConstants.Pending,
        };

        TenantContext.Opening.Add(entity);
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<OpeningModel> ApproveOpening(Guid jobId, ApproveOpeningJobModel model)
    {
        var entity = await TenantContext.Opening
            .FirstOrDefaultAsync(x => x.Id == model.OpeningId && x.JobId == jobId)
            .ThrowIfNotFoundAsync(nameof(ApproveOpening));

        var occurredAt = DateTime.UtcNow;
        entity.ApprovalStatus = OpeningApprovalStatusConstants.Approved;
        entity.ApprovedAt = occurredAt;
        entity.ApprovedByUserId = UserContextService.UserId;
        entity.OpenedAt = occurredAt;

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task<OpeningModel> RejectOpening(Guid jobId, RejectOpeningModel model)
    {
        var entity = await TenantContext.Opening
            .FirstOrDefaultAsync(x => x.Id == model.OpeningId && x.JobId == jobId)
            .ThrowIfNotFoundAsync(nameof(RejectOpening));

        entity.ApprovalStatus = OpeningApprovalStatusConstants.Rejected;
        entity.CloseReason = model.Reason;

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }

    public async Task<OpeningModel> CloseOpening(Guid jobId, CloseOpeningModel model)
    {
        var entity = await TenantContext.Opening
            .FirstOrDefaultAsync(x => x.Id == model.OpeningId && x.JobId == jobId)
            .ThrowIfNotFoundAsync(nameof(CloseOpening));

        entity.ClosedAt = DateTime.UtcNow;
        entity.CloseReason = model.CloseReason;

        await TenantContext.SaveChangesAsync();
        return entity.ToModel();
    }
}
