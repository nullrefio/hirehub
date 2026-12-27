using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Utilities;
using Nullref.HireHub.Services.Core.Features.Job.Models;
using Nullref.HireHub.Services.Core.Features.Job.Services;
using Nullref.HireHub.Services.Core.Features.Job.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Integration.Services;

public interface IIntegrationJobService
{
    /// <summary>Creates (201) or fully replaces (200) the job THIS client owns under <paramref name="externalId"/>
    /// (INTEGRATION-API-SPEC.md 6.2). Replaying the same request is safe; a payload older than the stored
    /// <c>sourceUpdatedAt</c> is ignored and returns the current job with <c>Applied = false</c>. Not a command and not an HTTP route: the
    /// Integration API is batch-only for writes, so this is the internal building block <see cref="UpsertBatch"/> falls back to.</summary>
    Task<IntegrationJobModel> Upsert(string externalId, UpsertIntegrationJobModel model);

    /// <summary>Up to <see cref="BatchUpsertIntegrationJobsModel.MaxItems"/> jobs, each exactly as <see cref="Upsert"/> would apply it, but set-based: the existing
    /// jobs, their statuses, the people and the company policy are read once for the whole batch and everything is written in ONE save
    /// (a few queries per batch instead of a dozen per job). Items are independent: one the single route would refuse comes back <c>Failed</c> with the
    /// same code and the others still apply. Always returns one result per item, in order.</summary>
    [CommandMethod]
    Task<IntegrationJobBatchResultModel> UpsertBatch(BatchUpsertIntegrationJobsModel model);

    /// <summary>One job this client owns. Any other client's id, a HireHub job's or an unknown id: 404 <c>job_not_found</c>.</summary>
    [QueryMethod]
    Task<IntegrationJobModel> Get(string externalId);

    /// <summary>This client's jobs as a change feed, oldest change first.</summary>
    [QueryMethod]
    Task<IntegrationFeedModel<IntegrationJobModel>> List(ListIntegrationJobsModel query);
}

/// <summary>
/// The jobs an integration client owns (Chunk 46c, INTEGRATION-API-SPEC.md 6.2). The caller is ALWAYS
/// <see cref="IIntegrationClientContextService"/> (filled by the IntegrationApi's client middleware from the token),
/// never the request body, and every query filters by its client id: a job of another client, or a job HireHub created,
/// is indistinguishable from an unknown id (404 <c>job_not_found</c>). The writes themselves are
/// <see cref="IJobService.CreateFromIntegration"/> / <see cref="IJobService.UpdateFromIntegration"/>; this service owns
/// the lookup, the <c>sourceUpdatedAt</c> ordering rule, the create-race retry and the response models.
/// </summary>
[ScopedLifetime]
public class IntegrationJobService(
    IServiceConfiguration serviceConfiguration,
    IIntegrationClientContextService clientContext,
    IIntegrationCareerSiteLinks careerSiteLinks,
    IIntegrationUserResolver userResolver,
    IJobService jobService)
    : ServiceBase(serviceConfiguration), IIntegrationJobService
{
    public async Task<IntegrationJobModel> Upsert(string externalId, UpsertIntegrationJobModel model)
    {
        var clientId = RequireClientId();
        IntegrationExternalId.EnsureValid(externalId);
        model.Validate();

        var push = model.ToPush(externalId, clientContext.Name ?? string.Empty);

        // The people (M20), resolved before anything is written: an unknown or deactivated user refuses the whole push.
        var recruiterUserId = await userResolver.ResolveOptional("externalRecruiterUserId", model.ExternalRecruiterUserId);
        var actors = model.ExternalActors == null
            ? null
            : (await userResolver.Resolve("externalActors", model.ExternalActors.Select(x => x.ExternalUserId).ToList()))
                .Zip(model.ExternalActors, (userId, actor) => (UserId: userId, actor.Role))
                .Distinct()
                .ToList();

        var existing = await FindOwned(clientId, externalId);
        var created = false;

        if (existing == null)
        {
            try
            {
                // A new job has no hiring-team rows yet, so they are added in the create save itself (no lookups, no extra saves)
                // and the response is built without re-reading what is already known: status is the pushed one (a new job
                // always records its first status event) and it cannot have applications yet.
                var newActors = NewJobActors(recruiterUserId, actors);
                var job = await jobService.CreateFromIntegration(clientId, push, clientContext.DefaultPipelineId, recruiterUserId ?? clientContext.DefaultRecruiterUserId, newActors);
                created = true;
                var hasPeople = recruiterUserId != null || actors != null || clientContext.DefaultRecruiterUserId != null;
                return await ToModel(job.Id, applied: true, created, knownStatus: push.Status, hasPeople: hasPeople);
            }
            catch (DbUpdateException)
            {
                // Lost a race with a concurrent create of the same (client, externalId): the unique index refused it.
                // Fall through to the update path against the winner's row (an idempotent replay).
                TenantContext.ChangeTracker.Clear();
                existing = await FindOwned(clientId, externalId);
                if (existing == null)
                    throw;
            }
        }

        // Ordering: a payload older than the last accepted one must not roll newer data back. Equal or newer applies
        // (an identical replay is a harmless rewrite); a payload without sourceUpdatedAt always applies.
        if (push.SourceUpdatedAt.HasValue && existing.SourceUpdatedAt.HasValue
            && push.SourceUpdatedAt.Value < existing.SourceUpdatedAt.Value)
        {
            return await ToModel(existing.Id, applied: false, created: false);
        }

        await jobService.UpdateFromIntegration(existing.Id, push);
        await ApplyPeople(existing.Id, recruiterUserId, actors);
        return await ToModel(existing.Id, applied: true, created);
    }

    public async Task<IntegrationJobBatchResultModel> UpsertBatch(BatchUpsertIntegrationJobsModel model)
    {
        var clientId = RequireClientId();
        model.ValidateEnvelope();

        var items = model.Items;
        var results = new IntegrationJobBatchItemResultModel?[items.Count];

        // 1. Per item and without the database: the id, the payload rules and the in-batch duplicate rule, in the order the single route applies them.
        var entries = new List<BatchEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var externalId = item.ExternalId?.Trim() ?? string.Empty;
            try
            {
                IntegrationExternalId.EnsureValid(externalId);
                if (!seen.Add(externalId))
                    throw new CodedUnprocessableException("duplicate_in_batch", $"The external id '{externalId}' appears more than once in this batch; only its first item was applied.");

                item.Validate();
                entries.Add(new BatchEntry(i, externalId, item, item.ToPush(externalId, clientContext.Name ?? string.Empty)));
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                results[i] = FailedItem(externalId, ex);
            }
        }

        if (entries.Count > 0)
            await ApplyBatch(clientId, entries, results);

        return new IntegrationJobBatchResultModel
        {
            Items = results.Select(x => x!).ToList(),
            Succeeded = results.Count(x => x!.Status != IntegrationBatchItemStatusConstants.Failed),
            Failed = results.Count(x => x!.Status == IntegrationBatchItemStatusConstants.Failed),
        };
    }

    /// <summary>Applies the valid items of a batch: reads what they need once, stages every item's write on the change tracker
    /// (a refused item adds nothing), saves once, then answers every item from one reload.</summary>
    private async Task ApplyBatch(Guid clientId, List<BatchEntry> entries, IntegrationJobBatchItemResultModel?[] results)
    {
        // 2. One read each of: this client's jobs among the ids (tracked, they are about to change), their statuses, the people.
        var externalIds = entries.Select(x => x.ExternalId).ToList();
        var existing = (await TenantContext.Job
                .Where(x => x.IntegrationClientId == clientId && externalIds.Contains(x.ExternalId!))
                .ToListAsync())
            .ToDictionary(x => x.ExternalId!, StringComparer.Ordinal);

        var statuses = existing.Count == 0
            ? new Dictionary<Guid, IntegrationJobStatusConstants>()
            : await IntegrationJobStatusResolver.Load(TenantContext, existing.Values.Select(x => x.Id).ToList());

        var userIds = entries.SelectMany(x => PeopleExternalIds(x.Item)).Distinct(StringComparer.Ordinal).ToList();
        var users = userIds.Count == 0
            ? new Dictionary<string, ResolvedIntegrationUser>(StringComparer.Ordinal)
            : await userResolver.Lookup(userIds);

        // The rows the people rules compare against, for the existing jobs whose push names a recruiter or a team (a new job has none).
        var peopleJobIds = entries
            .Where(x => existing.ContainsKey(x.ExternalId) && (x.Item.ExternalRecruiterUserId != null || x.Item.ExternalActors != null))
            .Select(x => existing[x.ExternalId].Id)
            .ToList();
        var linked = peopleJobIds.Count == 0 ? new HashSet<Guid>() : await userResolver.LinkedUserIds();
        var roleRows = peopleJobIds.Count == 0
            ? new Dictionary<Guid, List<TenantDataContext.Entity.JobRoleActor>>()
            : (await TenantContext.JobRoleActor.Where(x => peopleJobIds.Contains(x.JobId)).ToListAsync())
                .GroupBy(x => x.JobId).ToDictionary(g => g.Key, g => g.ToList());
        var openHistory = peopleJobIds.Count == 0
            ? new Dictionary<Guid, TenantDataContext.Entity.JobRecruiterHistory>()
            : (await TenantContext.JobRecruiterHistory.Where(x => peopleJobIds.Contains(x.JobId) && x.ValidTo == null).ToListAsync())
                .GroupBy(x => x.JobId).ToDictionary(g => g.Key, g => g.First());

        // 3. Stage every item. The company policy is read once for the whole batch (BeginIntegrationBatch) and the pipeline once.
        jobService.BeginIntegrationBatch();
        Guid? pipelineId = null;
        var staged = new List<StagedJob>();

        foreach (var entry in entries)
        {
            try
            {
                var recruiterUserId = entry.Item.ExternalRecruiterUserId == null
                    ? (Guid?)null
                    : userResolver.ResolveFrom("externalRecruiterUserId", [entry.Item.ExternalRecruiterUserId], users).Single();
                var actors = entry.Item.ExternalActors == null
                    ? null
                    : userResolver.ResolveFrom("externalActors", entry.Item.ExternalActors.Select(x => x.ExternalUserId).ToList(), users)
                        .Zip(entry.Item.ExternalActors, (userId, actor) => (UserId: userId, actor.Role))
                        .Distinct()
                        .ToList();

                if (!existing.TryGetValue(entry.ExternalId, out var job))
                {
                    pipelineId ??= await jobService.ResolveIntegrationPipelineId(clientContext.DefaultPipelineId);
                    var newId = await jobService.StageCreateFromIntegration(clientId, entry.Push, pipelineId.Value,
                        recruiterUserId ?? clientContext.DefaultRecruiterUserId, NewJobActors(recruiterUserId, actors));
                    staged.Add(new StagedJob(entry, newId, IntegrationBatchItemStatusConstants.Created, entry.Push.Status));
                    continue;
                }

                // Same ordering rule as the single route: an older payload changes nothing and comes back as the stored job.
                if (entry.Push.SourceUpdatedAt.HasValue && job.SourceUpdatedAt.HasValue && entry.Push.SourceUpdatedAt.Value < job.SourceUpdatedAt.Value)
                {
                    staged.Add(new StagedJob(entry, job.Id, IntegrationBatchItemStatusConstants.Ignored, statuses[job.Id]));
                    continue;
                }

                await jobService.StageUpdateFromIntegration(job.Id, entry.Push, statuses[job.Id]);
                StageExistingPeople(job, recruiterUserId, actors, linked, roleRows.GetValueOrDefault(job.Id) ?? [], openHistory.GetValueOrDefault(job.Id));
                staged.Add(new StagedJob(entry, job.Id, IntegrationBatchItemStatusConstants.Updated, entry.Push.Status));
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                // Everything an item can be refused for is checked before it touches the change tracker, so nothing of it is left to undo.
                results[entry.Index] = FailedItem(entry.ExternalId, ex);
            }
        }

        if (staged.Count == 0)
            return;

        // 4. One save for the whole batch. If it is refused (a concurrent create of the same id, a database constraint), nothing was
        // written, and the items go one by one through the single route, which resolves a race and pins a real failure on its item.
        if (staged.Any(x => x.Outcome != IntegrationBatchItemStatusConstants.Ignored))
        {
            try
            {
                await TenantContext.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                TenantContext.ChangeTracker.Clear();
                await ApplyOneByOne(staged.Select(x => x.Entry), results);
                return;
            }
        }

        // 5. Answer every item from one reload (what was saved, exactly), with one count query and one people query for the batch.
        TenantContext.ChangeTracker.Clear();
        var jobIds = staged.Select(x => x.JobId).ToList();
        var jobs = await TenantContext.Job.AsNoTracking().Where(x => jobIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        var counts = await LiveApplicationCounts(staged.Where(x => x.Outcome != IntegrationBatchItemStatusConstants.Created).Select(x => x.JobId).ToList());
        var people = await LoadPeople(jobs.Values.ToList());
        var siteUrl = await careerSiteLinks.GetSiteUrl();

        foreach (var s in staged)
        {
            results[s.Entry.Index] = new IntegrationJobBatchItemResultModel
            {
                ExternalId = s.Entry.ExternalId,
                Status = s.Outcome,
                Job = ToModel(jobs[s.JobId], s.Status, counts.GetValueOrDefault(s.JobId), siteUrl, people[s.JobId],
                    applied: s.Outcome != IntegrationBatchItemStatusConstants.Ignored, created: s.Outcome == IntegrationBatchItemStatusConstants.Created),
            };
        }
    }

    /// <summary>The slow, exact path: each item through <see cref="Upsert"/>, as if it had been its own request.</summary>
    private async Task ApplyOneByOne(IEnumerable<BatchEntry> entries, IntegrationJobBatchItemResultModel?[] results)
    {
        foreach (var entry in entries)
        {
            try
            {
                var job = await Upsert(entry.ExternalId, entry.Item);
                results[entry.Index] = new IntegrationJobBatchItemResultModel
                {
                    ExternalId = entry.ExternalId,
                    Status = !job.Applied ? IntegrationBatchItemStatusConstants.Ignored : job.Created ? IntegrationBatchItemStatusConstants.Created : IntegrationBatchItemStatusConstants.Updated,
                    Job = job,
                };
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                TenantContext.ChangeTracker.Clear();
                results[entry.Index] = FailedItem(entry.ExternalId, ex);
            }
        }
    }

    private static IntegrationJobBatchItemResultModel FailedItem(string externalId, Exception ex)
        => new() { ExternalId = externalId, Status = IntegrationBatchItemStatusConstants.Failed, Error = IntegrationBatchErrors.ToError(ex) };

    private static IEnumerable<string> PeopleExternalIds(BatchIntegrationJobItemModel item)
    {
        if (item.ExternalRecruiterUserId != null)
            yield return item.ExternalRecruiterUserId.Trim();

        foreach (var actor in item.ExternalActors ?? [])
            yield return actor.ExternalUserId.Trim();
    }

    /// <summary><see cref="ApplyPeople"/> for a job that already exists, staged on the change tracker from rows the batch loaded once: the
    /// recruiter cache and its history (what <see cref="IJobService.SetRecruiter"/> writes), then the Recruiter role row and the pushed team,
    /// with the same rule about which existing rows may go (only this client's own users). Null means "not sent, leave it".</summary>
    private void StageExistingPeople(TenantDataContext.Entity.Job job, Guid? recruiterUserId, List<(Guid UserId, JobRoleConstants Role)>? actors,
        HashSet<Guid> linked, List<TenantDataContext.Entity.JobRoleActor> rows, TenantDataContext.Entity.JobRecruiterHistory? openHistory)
    {
        if (recruiterUserId == null && actors == null)
            return;

        var snapshot = rows.ToList();

        if (recruiterUserId != null)
        {
            if (job.RecruiterUserId != recruiterUserId)
            {
                var occurredAt = DateTime.UtcNow;
                if (openHistory != null)
                    openHistory.ValidTo = occurredAt;

                TenantContext.JobRecruiterHistory.Add(new TenantDataContext.Entity.JobRecruiterHistory
                {
                    JobId = job.Id,
                    RecruiterUserId = recruiterUserId,
                    ValidFrom = openHistory == null ? job.CreatedTimestamp : occurredAt,
                    ValidTo = null,
                });
                job.RecruiterUserId = recruiterUserId;
            }

            foreach (var old in snapshot.Where(x => x.JobRole == JobRoleConstants.Recruiter && x.UserId != recruiterUserId && linked.Contains(x.UserId)))
                TenantContext.JobRoleActor.Remove(old);

            if (!snapshot.Any(x => x.JobRole == JobRoleConstants.Recruiter && x.UserId == recruiterUserId))
                TenantContext.JobRoleActor.Add(new TenantDataContext.Entity.JobRoleActor { JobId = job.Id, JobRole = JobRoleConstants.Recruiter, UserId = recruiterUserId.Value });
        }

        if (actors != null)
        {
            var wanted = actors.ToHashSet();
            foreach (var row in snapshot.Where(x => x.JobRole != JobRoleConstants.Recruiter && linked.Contains(x.UserId) && !wanted.Contains((x.UserId, x.JobRole))))
                TenantContext.JobRoleActor.Remove(row);

            // The team never holds the Recruiter role (validated), so the recruiter row added above cannot collide with these.
            foreach (var (userId, role) in wanted)
            {
                if (!snapshot.Any(x => x.UserId == userId && x.JobRole == role))
                    TenantContext.JobRoleActor.Add(new TenantDataContext.Entity.JobRoleActor { JobId = job.Id, JobRole = role, UserId = userId });
            }
        }
    }

    private sealed record BatchEntry(int Index, string ExternalId, BatchIntegrationJobItemModel Item, IntegrationJobPush Push);

    private sealed record StagedJob(BatchEntry Entry, Guid JobId, IntegrationBatchItemStatusConstants Outcome, IntegrationJobStatusConstants Status);

    public async Task<IntegrationJobModel> Get(string externalId)
    {
        var clientId = RequireClientId();
        IntegrationExternalId.EnsureValid(externalId);

        var job = await FindOwned(clientId, externalId) ?? throw NotFound();
        return await ToModel(job.Id, applied: true, created: false);
    }

    public async Task<IntegrationFeedModel<IntegrationJobModel>> List(ListIntegrationJobsModel query)
    {
        var clientId = RequireClientId();
        query.Validate();

        var jobs = TenantContext.Job.AsNoTracking().Where(x => x.IntegrationClientId == clientId);

        var since = query.UpdatedSinceUtc;
        if (since.HasValue)
            jobs = jobs.Where(x => x.ModifiedTimestamp >= since.Value);

        if (query.Status.HasValue)
        {
            // The status is the latest status event of the job (see IntegrationJobStatusResolver), read here as a
            // correlated subquery so filtering and paging stay in the database.
            var types = IntegrationJobStatusResolver.StatusEventTypes;
            var withLatest = jobs.Select(x => new
            {
                Job = x,
                Latest = TenantContext.JobEvent
                    .Where(e => e.JobId == x.Id && types.Contains(e.EventType))
                    .OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.CreatedTimestamp)
                    .Select(e => (JobEventTypeConstants?)e.EventType)
                    .FirstOrDefault(),
            });

            withLatest = query.Status.Value switch
            {
                IntegrationJobStatusConstants.Open => withLatest.Where(x => x.Latest == null || x.Latest == JobEventTypeConstants.Opened || x.Latest == JobEventTypeConstants.Reopened),
                IntegrationJobStatusConstants.OnHold => withLatest.Where(x => x.Latest == JobEventTypeConstants.OnHold),
                IntegrationJobStatusConstants.Closed => withLatest.Where(x => x.Latest == JobEventTypeConstants.Closed),
                IntegrationJobStatusConstants.Filled => withLatest.Where(x => x.Latest == JobEventTypeConstants.Filled),
                _ => withLatest.Where(x => x.Latest == JobEventTypeConstants.Cancelled),
            };

            jobs = withLatest.Select(x => x.Job);
        }

        var total = await jobs.CountAsync();
        var page = await jobs
            .OrderBy(x => x.ModifiedTimestamp).ThenBy(x => x.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .ToListAsync();

        var ids = page.Select(x => x.Id).ToList();
        var statuses = await IntegrationJobStatusResolver.Load(TenantContext, ids);
        var counts = await LiveApplicationCounts(ids);
        var siteUrl = await careerSiteLinks.GetSiteUrl();

        var people = await LoadPeople(page);

        var items = page.Select(x => ToModel(x, statuses[x.Id], counts.GetValueOrDefault(x.Id), siteUrl, people[x.Id], applied: true, created: false)).ToList();

        return new IntegrationFeedModel<IntegrationJobModel>
        {
            Items = items,
            Page = query.Page,
            PageSize = query.PageSize,
            TotalItems = total,
            HasMore = (long)query.Page * query.PageSize < total,
            NextUpdatedSince = items.Count > 0 ? items.Max(x => x.UpdatedAt) : since,
        };
    }

    /// <summary>Applies the pushed people to a job (M20). The recruiter is set through <see cref="IJobService.SetRecruiter"/> (history included) and
    /// also holds the Recruiter role on the job, like a job opened in HireHub; the previous recruiter's role row goes only when that person is one of this
    /// client's users. A pushed hiring team makes THIS client's users on the team exactly the listed ones: members a HireHub recruiter added by hand
    /// are never removed. Null means "not sent, leave it".</summary>
    private async Task ApplyPeople(Guid jobId, Guid? recruiterUserId, List<(Guid UserId, JobRoleConstants Role)>? actors)
    {
        if (recruiterUserId == null && actors == null)
            return;

        var linked = await userResolver.LinkedUserIds();
        var rows = await TenantContext.JobRoleActor.AsNoTracking().Where(x => x.JobId == jobId).ToListAsync();

        if (recruiterUserId != null)
        {
            await jobService.SetRecruiter(jobId, new SetJobRecruiterModel { RecruiterUserId = recruiterUserId });

            foreach (var old in rows.Where(x => x.JobRole == JobRoleConstants.Recruiter && x.UserId != recruiterUserId && linked.Contains(x.UserId)))
                await jobService.DeleteActor(jobId, new DeleteActorJobModel { ActorId = old.Id });

            if (!rows.Any(x => x.JobRole == JobRoleConstants.Recruiter && x.UserId == recruiterUserId))
                await jobService.CreateActor(jobId, new CreateJobRoleActorModel { UserId = recruiterUserId.Value, JobRole = JobRoleConstants.Recruiter });
        }

        if (actors != null)
        {
            var wanted = actors.ToHashSet();
            foreach (var row in rows.Where(x => x.JobRole != JobRoleConstants.Recruiter && linked.Contains(x.UserId) && !wanted.Contains((x.UserId, x.JobRole))))
                await jobService.DeleteActor(jobId, new DeleteActorJobModel { ActorId = row.Id });

            foreach (var (userId, role) in wanted)
            {
                if (!rows.Any(x => x.UserId == userId && x.JobRole == role))
                    await jobService.CreateActor(jobId, new CreateJobRoleActorModel { UserId = userId, JobRole = role });
            }
        }
    }

    /// <summary>The hiring-team rows a brand-new job starts with: the pushed recruiter (Recruiter role) plus the pushed team, each (user, role) once.
    /// Same rows <see cref="ApplyPeople"/> would create on an empty job, minus the per-row existence checks and saves.</summary>
    private static List<(Guid UserId, JobRoleConstants Role)>? NewJobActors(Guid? recruiterUserId, List<(Guid UserId, JobRoleConstants Role)>? actors)
    {
        if (recruiterUserId == null && actors == null)
            return null;

        var rows = new List<(Guid UserId, JobRoleConstants Role)>();
        if (recruiterUserId != null)
            rows.Add((recruiterUserId.Value, JobRoleConstants.Recruiter));

        rows.AddRange(actors ?? []);
        return rows.Distinct().ToList();
    }

    /// <summary>The recruiter and hiring team of these jobs as the client's own user ids; people who are not this client's users are left out.</summary>
    private async Task<Dictionary<Guid, (string? Recruiter, List<IntegrationJobActorModel> Actors)>> LoadPeople(IReadOnlyCollection<TenantDataContext.Entity.Job> jobs)
    {
        var result = jobs.ToDictionary(x => x.Id, _ => ((string?)null, new List<IntegrationJobActorModel>()));
        if (jobs.Count == 0 || !clientContext.HasClient)
            return result;

        var clientId = clientContext.ClientId!.Value;
        var jobIds = jobs.Select(x => x.Id).ToList();
        var actorRows = await TenantContext.JobRoleActor.AsNoTracking().Where(x => jobIds.Contains(x.JobId)).ToListAsync();

        var userIds = actorRows.Select(x => x.UserId).Concat(jobs.Where(x => x.RecruiterUserId.HasValue).Select(x => x.RecruiterUserId!.Value)).Distinct().ToList();
        if (userIds.Count == 0)
            return result;

        var external = (await TenantContext.ExternalReference.AsNoTracking()
                .Where(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.User && userIds.Contains(x.LocalId))
                .Select(x => new { x.LocalId, x.ExternalId })
                .ToListAsync())
            .ToDictionary(x => x.LocalId, x => x.ExternalId);

        foreach (var job in jobs)
        {
            var recruiter = job.RecruiterUserId.HasValue ? external.GetValueOrDefault(job.RecruiterUserId.Value) : null;
            var team = actorRows
                .Where(x => x.JobId == job.Id && x.JobRole != JobRoleConstants.Recruiter && external.ContainsKey(x.UserId))
                .OrderBy(x => external[x.UserId], StringComparer.Ordinal).ThenBy(x => x.JobRole)
                .Select(x => new IntegrationJobActorModel { ExternalUserId = external[x.UserId], Role = x.JobRole })
                .ToList();
            result[job.Id] = (recruiter, team);
        }

        return result;
    }

    private Guid RequireClientId()
        => clientContext.HasClient
            ? clientContext.ClientId!.Value
            : throw new InvalidOperationException("No integration client is bound to this request.");

    private static CodedNotFoundException NotFound()
        => new("job_not_found", "No job with this external id exists for this client.");

    private Task<TenantDataContext.Entity.Job?> FindOwned(Guid clientId, string externalId)
        => TenantContext.Job.AsNoTracking()
            .FirstOrDefaultAsync(x => x.IntegrationClientId == clientId && x.ExternalId == externalId);

    /// <summary>Reloads the job (a fresh read, so it shows exactly what was saved) and builds the response.</summary>
    /// <param name="knownStatus">Set only for a job created by this very call, whose status and (zero) live applications are already known,
    /// so neither is queried.</param>
    /// <param name="hasPeople">False when nothing could have given the job a recruiter or team, so the people lookup is skipped.</param>
    private async Task<IntegrationJobModel> ToModel(Guid jobId, bool applied, bool created, IntegrationJobStatusConstants? knownStatus = null, bool hasPeople = true)
    {
        var job = await TenantContext.Job.AsNoTracking().FirstAsync(x => x.Id == jobId);
        var status = knownStatus ?? await IntegrationJobStatusResolver.Load(TenantContext, jobId);
        var applicationCount = knownStatus.HasValue ? 0 : (await LiveApplicationCounts([jobId])).GetValueOrDefault(jobId);
        var people = hasPeople
            ? (await LoadPeople([job]))[jobId]
            : ((string?)null, new List<IntegrationJobActorModel>());
        return ToModel(job, status, applicationCount, await careerSiteLinks.GetSiteUrl(), people, applied, created);
    }

    private IntegrationJobModel ToModel(TenantDataContext.Entity.Job job, IntegrationJobStatusConstants status, int applicationCount, string? siteUrl, (string? Recruiter, List<IntegrationJobActorModel> Actors) people, bool applied, bool created)
    {
        var visible = job is { IsPosted: true, IsOpen: true, IsConfidential: false };
        return new IntegrationJobModel
        {
            Id = job.Id,
            ExternalId = job.ExternalId ?? string.Empty,
            Title = job.Title,
            Summary = job.Summary,
            Description = job.Description,
            Location = job.Location,
            Specialty = job.Specialty,
            Facility = job.Facility,
            EmploymentType = job.EmploymentType,
            StartDate = job.StartDate.ToDateOnly(),
            DurationWeeks = job.DurationWeeks,
            Shift = job.Shift,
            Compensation = IntegrationExtensions.ToCompensation(job.CompensationMin, job.CompensationMax, job.CompensationCurrency, job.CompensationPeriod),
            Status = status,
            ExternalUrl = job.ExternalUrl,
            SourceUpdatedAt = job.SourceUpdatedAt?.AsUtc(),
            ExternalRecruiterUserId = people.Recruiter,
            ExternalActors = people.Actors,
            IsPosted = job.IsPosted,
            PostedAt = job.PostedAt?.AsUtc(),
            CareerSiteUrl = visible ? careerSiteLinks.JobUrl(siteUrl, job.Id) : null,
            ApplicationCount = applicationCount,
            CreatedAt = job.CreatedTimestamp.AsUtc(),
            UpdatedAt = job.ModifiedTimestamp.AsUtc(),
            Applied = applied,
            Created = created,
        };
    }

    /// <summary>Applications on each job that are still live: the ticket's current stage is Active or OnHold (the same
    /// rule as the public duplicate-application check). Counts only, never a name.</summary>
    private async Task<Dictionary<Guid, int>> LiveApplicationCounts(IReadOnlyCollection<Guid> jobIds)
    {
        if (jobIds.Count == 0)
            return [];

        var ids = jobIds.ToList();
        return (await TenantContext.Ticket.AsNoTracking()
                .Where(x => ids.Contains(x.JobId) && (x.CurrentStage!.Kind == StageKindConstants.Active || x.CurrentStage!.Kind == StageKindConstants.OnHold))
                .GroupBy(x => x.JobId)
                .Select(g => new { JobId = g.Key, Count = g.Count() })
                .ToListAsync())
            .ToDictionary(x => x.JobId, x => x.Count);
    }
}
