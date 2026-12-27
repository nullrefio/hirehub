using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.Application.Utilities;
using Nullref.HireHub.Services.Core.Features.Audit.Models;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Utilities;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;
using ExternalReference = Nullref.HireHub.DataStorage.TenantDataContext.Entity.ExternalReference;
using ExternalReferenceProfile = Nullref.HireHub.DataStorage.TenantDataContext.Entity.ExternalReferenceProfile;

namespace Nullref.HireHub.Services.Core.Features.Integration.Services;

public interface IIntegrationCandidateService
{
    /// <summary>Creates or updates this client's candidate under <paramref name="externalId"/>
    /// (INTEGRATION-API-SPEC.md 6.4). A first write is matched to an existing HireHub candidate by normalised email, else
    /// creates one. Replaying the same request is safe; a payload older than the stored <c>sourceUpdatedAt</c> is ignored
    /// and returns the current view with <c>Applied = false</c>. Internal building block of <see cref="UpsertBatch"/> (its fallback when the
    /// batch's single save is refused): the API has no single-candidate write, so this is not a command.</summary>
    Task<IntegrationCandidateModel> Upsert(string externalId, UpsertIntegrationCandidateModel model);

    /// <summary>Up to <see cref="BatchUpsertIntegrationCandidatesModel.MaxItems"/> candidates, each exactly as <see cref="Upsert"/> would apply it, but set-based: the
    /// client's references and the HireHub candidates behind them or sharing an email are read once for the whole batch and everything is
    /// written in ONE save, with its audit entries in one bulk write (a few queries per batch instead of a dozen per candidate). Items are independent: one
    /// the single upsert would refuse comes back <c>Failed</c> with the same code and the others still apply. A payload older than the stored
    /// <c>sourceUpdatedAt</c> is <c>Ignored</c> (the stored view is returned, <c>Applied = false</c>). Always returns one result per item, in order.</summary>
    [CommandMethod]
    Task<IntegrationCandidateBatchResultModel> UpsertBatch(BatchUpsertIntegrationCandidatesModel model);

    /// <summary>The candidate as THIS client sent it. Any other client's id, or an unknown one: 404 <c>candidate_not_found</c>.</summary>
    [QueryMethod]
    Task<IntegrationCandidateModel> Get(string externalId);

    /// <summary>Removes THIS client's link to each of up to <see cref="IntegrationCandidateActionBatchModel.MaxItems"/> candidates (what <see cref="Delete"/> does for one),
    /// in one save with the audit entries in one bulk write. The HireHub candidates, their applications and resumes are kept. A linked item comes back
    /// <c>Updated</c> without a candidate; an unknown or foreign id is <c>Failed</c> with <c>candidate_not_found</c>. One result per item, in order.</summary>
    [CommandMethod]
    Task<IntegrationCandidateBatchResultModel> UnlinkBatch(IntegrationCandidateActionBatchModel model);

    /// <summary>Stores or replaces the resume of each of up to <see cref="UploadIntegrationCandidateResumesModel.MaxItems"/> candidates (what <see cref="UploadResume"/> does
    /// for one: PDF, DOC or DOCX, at most 10 MB, latest upload wins, nothing is parsed), the candidates read once and saved once. Each item is judged on its own
    /// (a file over the limit is <c>Failed</c> with 413 <c>payload_too_large</c>, a wrong type 422, an unknown candidate 404); the others still apply. One result per item, in order.</summary>
    [CommandMethod]
    Task<IntegrationCandidateBatchResultModel> UploadResumeBatch(UploadIntegrationCandidateResumesModel model);

    /// <summary>Stores or replaces the resume (PDF, DOC, DOCX, at most 10 MB). Latest upload wins; nothing is parsed. Internal building block of
    /// <see cref="UploadResumeBatch"/> (its fallback when the batch's save is refused), not a command.</summary>
    Task<IntegrationCandidateModel> UploadResume(string externalId, UploadIntegrationCandidateResumeModel model);

    /// <summary>Removes THIS client's link to the candidate and writes an audit entry. The HireHub candidate, their tickets and
    /// resume are kept (retention and legal hold may apply; erasure is phase 2). Internal building block of <see cref="UnlinkBatch"/>, not a command.</summary>
    Task Delete(string externalId);

    /// <summary>Starts a staged, set-based run of candidate upserts for a batch of applications: reads the client's references for
    /// <paramref name="candidateExternalIds"/> and the HireHub candidates behind them or sharing one of <paramref name="inlineEmails"/>
    /// (two queries however many), after which <see cref="IIntegrationCandidateBatch.StageUpsert"/> applies each inline candidate exactly as
    /// <see cref="Upsert"/> would, on the change tracker only, so the caller saves once. Internal-caller-only.</summary>
    Task<IIntegrationCandidateBatch> BeginBatch(IReadOnlyCollection<string> candidateExternalIds, IReadOnlyCollection<string> inlineEmails);
}

/// <summary>What <see cref="IIntegrationCandidateBatch.StageUpsert"/> did to one candidate.</summary>
public sealed record IntegrationCandidateStageResult(Guid CandidateId, bool Created, bool MatchedExisting, bool Applied);

/// <summary>A run of staged candidate upserts (see <see cref="IIntegrationCandidateService.BeginBatch"/>). It keeps the batch's own view of the
/// client's references and candidates, so a candidate sent inline by one application is found, exactly as if it had been committed, by the next
/// application of the same batch.</summary>
public interface IIntegrationCandidateBatch
{
    /// <summary>The client's reference for its candidate id as the batch sees it now (loaded, or staged earlier in the batch); null when there is none.</summary>
    ExternalReference? Reference(string externalId);

    /// <summary>The HireHub candidate with this id, as the batch sees it now (what was loaded or staged); null when it is not part of the batch.</summary>
    TenantDataContext.Entity.Candidate? CandidateById(Guid candidateId);

    /// <summary>The ids of the HireHub candidates the batch loaded (behind the client's references or sharing an inline email). A staged new candidate
    /// is not in it: it cannot have applications yet.</summary>
    IReadOnlyCollection<Guid> LoadedCandidateIds { get; }

    /// <summary>Applies one inline candidate exactly as <see cref="IIntegrationCandidateService.Upsert"/> would (matching by email, ordering rule, last write wins),
    /// staged only. Throws the same 409 <c>email_belongs_to_another_candidate</c>, BEFORE changing anything. The model must already be validated.</summary>
    IntegrationCandidateStageResult StageUpsert(string externalId, UpsertIntegrationCandidateModel model);

    /// <summary>The audit entries the staged writes call for, in the order they happened. The caller writes them (once) after its save.</summary>
    IReadOnlyList<AuditLogEntry> Audits { get; }
}

/// <summary>
/// The candidates an integration client sends (Chunk 46d, INTEGRATION-API-SPEC.md 6.4). The caller is ALWAYS
/// <see cref="IIntegrationClientContextService"/>, never the request body, and every lookup goes through the client's own
/// <see cref="ExternalReference"/>: a candidate exists for a client only while it holds a reference to
/// it, so another client's id is indistinguishable from an unknown one (404 <c>candidate_not_found</c>).
///
/// The HireHub <see cref="TenantDataContext.Entity.Candidate"/> row is shared between clients and recruiters and last write
/// wins (owner decision 2026-09-29), so a client is never shown that row: it is shown what IT last sent, kept on its reference
/// (<c>ClientProfile</c>). No automation fires for integration traffic (owner decision 2026-09-29), so this service writes the
/// Candidate directly instead of going through <see cref="ICandidateService.Create"/> (which fires
/// <c>CandidateCreated</c>) and sets the source through <see cref="ICandidateService.SetSource"/>, which does not.
/// Every write is audited under the token and the client (AuditService reads them from the same context).
/// The API writes candidates only in batches (<see cref="UpsertBatch"/>, <see cref="UnlinkBatch"/>, <see cref="UploadResumeBatch"/>); <see cref="Upsert"/>,
/// <see cref="UploadResume"/> and <see cref="Delete"/> are the single-candidate building blocks those batches fall back to.
/// </summary>
[ScopedLifetime]
public class IntegrationCandidateService(
    IServiceConfiguration serviceConfiguration,
    IIntegrationClientContextService clientContext,
    ICandidateService candidateService,
    IResumeStorageService resumeStorageService,
    IIntegrationApplicationViewBuilder applicationViewBuilder,
    IAuditService auditService)
    : ServiceBase(serviceConfiguration), IIntegrationCandidateService
{
    public async Task<IntegrationCandidateModel> Upsert(string externalId, UpsertIntegrationCandidateModel model)
    {
        var clientId = RequireClientId();
        IntegrationExternalId.EnsureValid(externalId);
        model.Validate();

        var incoming = Incoming.From(model);

        var reference = await FindReference(clientId, externalId);
        if (reference == null)
        {
            try
            {
                return await Create(clientId, externalId, incoming);
            }
            catch (DbUpdateException)
            {
                // Lost a race with a concurrent create of the same (client, externalId): the unique index refused it and
                // rolled back the candidate that went with it. Continue as an update of the winner's row (an idempotent replay).
                TenantContext.ChangeTracker.Clear();
                reference = await FindReference(clientId, externalId);
                if (reference == null)
                    throw;
            }
        }

        return await Update(reference, incoming);
    }

    public async Task<IntegrationCandidateModel> Get(string externalId)
    {
        var clientId = RequireClientId();
        IntegrationExternalId.EnsureValid(externalId);

        var reference = await TenantContext.ExternalReference.AsNoTracking()
            .FirstOrDefaultAsync(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.Candidate && x.ExternalId == externalId)
            ?? throw NotFound();

        var model = ToModel(reference, matchedExisting: false, created: false, applied: true);

        // Chunk 46e: this client's applications of the person, through the same view as GET /applications. Only tickets the
        // client created itself (Ticket.IntegrationClientId) are read: a recruiter's, the career site's or another client's
        // application of the same person is not the client's to see.
        var tickets = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.CandidateId == reference.LocalId && x.IntegrationClientId == clientId)
            .OrderBy(x => x.CreatedTimestamp).ThenBy(x => x.Id)
            .ToListAsync();
        model.Applications = await applicationViewBuilder.Build(clientId, tickets);
        return model;
    }

    public async Task<IntegrationCandidateModel> UploadResume(string externalId, UploadIntegrationCandidateResumeModel model)
    {
        var clientId = RequireClientId();
        IntegrationExternalId.EnsureValid(externalId);
        var contentType = ValidateResume(model);

        var reference = await FindReference(clientId, externalId) ?? throw NotFound();
        var candidate = await TenantContext.Candidate.FirstOrDefaultAsync(x => x.Id == reference.LocalId)
            ?? throw NotFound();

        // Stored under a server-generated key (never a client-supplied name), never fetched from a URL, never parsed.
        var storageKey = await resumeStorageService.Store(model.FileBytes, contentType);
        var fileName = SafeFileName(model.FileName);

        candidate.ResumeUrl = storageKey;
        candidate.ResumeFileName = fileName;

        var profile = reference.ClientProfile ?? new ExternalReferenceProfile();
        reference.ClientProfile = Copy(profile, resumeFileName: fileName);

        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.Candidate, candidate.Id, AuditActionConstants.Update,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        return ToModel(reference, matchedExisting: false, created: false, applied: true);
    }

    public async Task Delete(string externalId)
    {
        var clientId = RequireClientId();
        IntegrationExternalId.EnsureValid(externalId);

        var reference = await FindReference(clientId, externalId) ?? throw NotFound();

        TenantContext.ExternalReference.Remove(reference);
        await TenantContext.SaveChangesAsync();

        // SubjectId is the reference's own id (what was unlinked); the candidate id is not repeated because it stays untouched.
        await auditService.Log(AuditSubjectTypeConstants.ExternalReference, reference.Id, AuditActionConstants.Delete,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
    }

    // ---------- batches ----------

    public async Task<IntegrationCandidateBatchResultModel> UpsertBatch(BatchUpsertIntegrationCandidatesModel model)
    {
        RequireClientId();
        model.ValidateEnvelope();

        var items = model.Items;
        var results = new IntegrationCandidateBatchItemResultModel?[items.Count];

        // 1. Per item and without the database: the id, the in-batch duplicate rule and the payload rules, in the order the single upsert applies them.
        var entries = new List<UpsertEntry>();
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
                entries.Add(new UpsertEntry(i, externalId, item));
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                results[i] = FailedItem(externalId, ex);
            }
        }

        if (entries.Count > 0)
            await ApplyUpsertBatch(entries, results);

        return ToResult(results);
    }

    /// <summary>Stages every valid item on one <see cref="BeginBatch"/> (a refused item stages nothing), saves once, writes the audit entries in bulk, then answers
    /// every item from the tracked rows. If the save is refused (a concurrent create of the same id, a database constraint) nothing was written, and the items go one
    /// by one through <see cref="Upsert"/>, which resolves a race and pins a real failure on its item.</summary>
    private async Task ApplyUpsertBatch(List<UpsertEntry> entries, IntegrationCandidateBatchItemResultModel?[] results)
    {
        var batch = await BeginBatch(entries.Select(x => x.ExternalId).ToList(), entries.Select(x => x.Item.Email).ToList());

        var staged = new List<(UpsertEntry Entry, IntegrationCandidateStageResult Result)>();
        foreach (var entry in entries)
        {
            try
            {
                staged.Add((entry, batch.StageUpsert(entry.ExternalId, entry.Item)));
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                // StageUpsert checks everything an item can be refused for (the email held by another candidate) before it changes anything.
                results[entry.Index] = FailedItem(entry.ExternalId, ex);
            }
        }

        if (staged.Count == 0)
            return;

        if (TenantContext.ChangeTracker.HasChanges())
        {
            try
            {
                await TenantContext.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                TenantContext.ChangeTracker.Clear();
                await UpsertOneByOne(staged.Select(x => x.Entry), results);
                return;
            }
        }

        if (batch.Audits.Count > 0)
            await auditService.LogMany(batch.Audits.ToList());

        foreach (var (entry, outcome) in staged)
        {
            var reference = batch.Reference(entry.ExternalId)!;
            results[entry.Index] = new IntegrationCandidateBatchItemResultModel
            {
                ExternalId = entry.ExternalId,
                Status = !outcome.Applied ? IntegrationBatchItemStatusConstants.Ignored
                    : outcome.Created ? IntegrationBatchItemStatusConstants.Created
                    : IntegrationBatchItemStatusConstants.Updated,
                Candidate = ToModel(reference, outcome.MatchedExisting, outcome.Created, outcome.Applied),
            };
        }
    }

    /// <summary>The slow, exact path: each item through <see cref="Upsert"/>, as if it had been its own request.</summary>
    private async Task UpsertOneByOne(IEnumerable<UpsertEntry> entries, IntegrationCandidateBatchItemResultModel?[] results)
    {
        foreach (var entry in entries)
        {
            try
            {
                var candidate = await Upsert(entry.ExternalId, entry.Item);
                results[entry.Index] = new IntegrationCandidateBatchItemResultModel
                {
                    ExternalId = entry.ExternalId,
                    Status = !candidate.Applied ? IntegrationBatchItemStatusConstants.Ignored
                        : candidate.Created ? IntegrationBatchItemStatusConstants.Created
                        : IntegrationBatchItemStatusConstants.Updated,
                    Candidate = candidate,
                };
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                TenantContext.ChangeTracker.Clear();
                results[entry.Index] = FailedItem(entry.ExternalId, ex);
            }
        }
    }

    public async Task<IntegrationCandidateBatchResultModel> UnlinkBatch(IntegrationCandidateActionBatchModel model)
    {
        var clientId = RequireClientId();
        model.ValidateEnvelope();

        var items = model.Items;
        var results = new IntegrationCandidateBatchItemResultModel?[items.Count];

        var entries = new List<ActionEntry>();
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
                entries.Add(new ActionEntry(i, externalId));
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                results[i] = FailedItem(externalId, ex);
            }
        }

        if (entries.Count > 0)
            await ApplyUnlinkBatch(clientId, entries, results);

        return ToResult(results);
    }

    private async Task ApplyUnlinkBatch(Guid clientId, List<ActionEntry> entries, IntegrationCandidateBatchItemResultModel?[] results)
    {
        var externalIds = entries.Select(x => x.ExternalId).ToList();
        var references = (await TenantContext.ExternalReference
                .Where(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.Candidate && externalIds.Contains(x.ExternalId))
                .ToListAsync())
            .ToDictionary(x => x.ExternalId, StringComparer.Ordinal);

        var removed = new List<(ActionEntry Entry, ExternalReference Reference)>();
        foreach (var entry in entries)
        {
            if (!references.TryGetValue(entry.ExternalId, out var reference))
            {
                results[entry.Index] = FailedItem(entry.ExternalId, NotFound());
                continue;
            }

            TenantContext.ExternalReference.Remove(reference);
            removed.Add((entry, reference));
        }

        if (removed.Count == 0)
            return;

        try
        {
            await TenantContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            TenantContext.ChangeTracker.Clear();
            await UnlinkOneByOne(removed.Select(x => x.Entry), results);
            return;
        }

        // SubjectId is the reference's own id (what was unlinked); the candidate id is not repeated because it stays untouched.
        await auditService.LogMany(removed
            .Select(x => new AuditLogEntry(AuditSubjectTypeConstants.ExternalReference, x.Reference.Id, AuditActionConstants.Delete, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting))
            .ToList());

        foreach (var (entry, _) in removed)
            results[entry.Index] = new IntegrationCandidateBatchItemResultModel { ExternalId = entry.ExternalId, Status = IntegrationBatchItemStatusConstants.Updated };
    }

    /// <summary>The slow, exact path: each item through <see cref="Delete"/>.</summary>
    private async Task UnlinkOneByOne(IEnumerable<ActionEntry> entries, IntegrationCandidateBatchItemResultModel?[] results)
    {
        foreach (var entry in entries)
        {
            try
            {
                await Delete(entry.ExternalId);
                results[entry.Index] = new IntegrationCandidateBatchItemResultModel { ExternalId = entry.ExternalId, Status = IntegrationBatchItemStatusConstants.Updated };
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                TenantContext.ChangeTracker.Clear();
                results[entry.Index] = FailedItem(entry.ExternalId, ex);
            }
        }
    }

    public async Task<IntegrationCandidateBatchResultModel> UploadResumeBatch(UploadIntegrationCandidateResumesModel model)
    {
        var clientId = RequireClientId();
        model.ValidateEnvelope();

        var items = model.Items;
        var results = new IntegrationCandidateBatchItemResultModel?[items.Count];

        var entries = new List<ResumeEntry>();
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

                // A file over the limit is a 413 on its item (the single route answered 413 for the whole request): the rest still apply.
                if (item.TooLarge || (item.FileBytes?.Length ?? 0) > ResumeUploadConstraints.MaxBytes)
                {
                    results[i] = new IntegrationCandidateBatchItemResultModel
                    {
                        ExternalId = externalId,
                        Status = IntegrationBatchItemStatusConstants.Failed,
                        Error = new IntegrationBatchErrorModel
                        {
                            Code = PayloadTooLargeCode,
                            Status = 413,
                            Message = $"The resume exceeds the {ResumeUploadConstraints.MaxBytes / (1024 * 1024)} MB limit.",
                        },
                    };
                    continue;
                }

                var contentType = ValidateResume(item.FileBytes ?? [], item.FileName, item.ContentType);
                entries.Add(new ResumeEntry(i, externalId, item, contentType));
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                results[i] = FailedItem(externalId, ex);
            }
        }

        if (entries.Count > 0)
            await ApplyResumeBatch(clientId, entries, results);

        return ToResult(results);
    }

    private async Task ApplyResumeBatch(Guid clientId, List<ResumeEntry> entries, IntegrationCandidateBatchItemResultModel?[] results)
    {
        // One read of the client's references among the ids and one of the candidates behind them (tracked: they are about to change).
        var externalIds = entries.Select(x => x.ExternalId).ToList();
        var references = (await TenantContext.ExternalReference
                .Where(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.Candidate && externalIds.Contains(x.ExternalId))
                .ToListAsync())
            .ToDictionary(x => x.ExternalId, StringComparer.Ordinal);
        var candidateIds = references.Values.Select(x => x.LocalId).Distinct().ToList();
        var candidates = candidateIds.Count == 0
            ? new Dictionary<Guid, TenantDataContext.Entity.Candidate>()
            : await TenantContext.Candidate.Where(x => candidateIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id);

        var staged = new List<(ResumeEntry Entry, ExternalReference Reference, TenantDataContext.Entity.Candidate Candidate)>();
        foreach (var entry in entries)
        {
            if (!references.TryGetValue(entry.ExternalId, out var reference) || !candidates.TryGetValue(reference.LocalId, out var candidate))
            {
                results[entry.Index] = FailedItem(entry.ExternalId, NotFound());
                continue;
            }

            // Stored under a server-generated key (never a client-supplied name), never fetched from a URL, never parsed.
            var storageKey = await resumeStorageService.Store(entry.Item.FileBytes, entry.ContentType);
            var fileName = SafeFileName(entry.Item.FileName);

            candidate.ResumeUrl = storageKey;
            candidate.ResumeFileName = fileName;
            reference.ClientProfile = Copy(reference.ClientProfile ?? new ExternalReferenceProfile(), resumeFileName: fileName);
            staged.Add((entry, reference, candidate));
        }

        if (staged.Count == 0)
            return;

        try
        {
            await TenantContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            TenantContext.ChangeTracker.Clear();
            await UploadResumeOneByOne(staged.Select(x => x.Entry), results);
            return;
        }

        await auditService.LogMany(staged
            .Select(x => new AuditLogEntry(AuditSubjectTypeConstants.Candidate, x.Candidate.Id, AuditActionConstants.Update, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting))
            .ToList());

        foreach (var (entry, reference, _) in staged)
        {
            results[entry.Index] = new IntegrationCandidateBatchItemResultModel
            {
                ExternalId = entry.ExternalId,
                Status = IntegrationBatchItemStatusConstants.Updated,
                Candidate = ToModel(reference, matchedExisting: false, created: false, applied: true),
            };
        }
    }

    /// <summary>The slow, exact path: each item through <see cref="UploadResume"/>.</summary>
    private async Task UploadResumeOneByOne(IEnumerable<ResumeEntry> entries, IntegrationCandidateBatchItemResultModel?[] results)
    {
        foreach (var entry in entries)
        {
            try
            {
                var candidate = await UploadResume(entry.ExternalId, new UploadIntegrationCandidateResumeModel
                {
                    FileBytes = entry.Item.FileBytes,
                    FileName = entry.Item.FileName,
                    ContentType = entry.Item.ContentType,
                });
                results[entry.Index] = new IntegrationCandidateBatchItemResultModel { ExternalId = entry.ExternalId, Status = IntegrationBatchItemStatusConstants.Updated, Candidate = candidate };
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                TenantContext.ChangeTracker.Clear();
                results[entry.Index] = FailedItem(entry.ExternalId, ex);
            }
        }
    }

    private const string PayloadTooLargeCode = "payload_too_large";

    private static IntegrationCandidateBatchItemResultModel FailedItem(string externalId, Exception ex)
        => new() { ExternalId = externalId, Status = IntegrationBatchItemStatusConstants.Failed, Error = IntegrationBatchErrors.ToError(ex) };

    private static IntegrationCandidateBatchResultModel ToResult(IntegrationCandidateBatchItemResultModel?[] results)
        => new()
        {
            Items = results.Select(x => x!).ToList(),
            Succeeded = results.Count(x => x!.Status != IntegrationBatchItemStatusConstants.Failed),
            Failed = results.Count(x => x!.Status == IntegrationBatchItemStatusConstants.Failed),
        };

    private sealed record UpsertEntry(int Index, string ExternalId, BatchIntegrationCandidateItemModel Item);

    private sealed record ActionEntry(int Index, string ExternalId);

    private sealed record ResumeEntry(int Index, string ExternalId, UploadIntegrationCandidateResumeItemModel Item, string ContentType);

    public async Task<IIntegrationCandidateBatch> BeginBatch(IReadOnlyCollection<string> candidateExternalIds, IReadOnlyCollection<string> inlineEmails)
    {
        var clientId = RequireClientId();
        var ids = candidateExternalIds.Distinct(StringComparer.Ordinal).ToList();
        var emails = inlineEmails.Select(x => x.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToList();

        var references = ids.Count == 0
            ? []
            : await TenantContext.ExternalReference
                .Where(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.Candidate && ids.Contains(x.ExternalId))
                .ToListAsync();

        var candidateIds = references.Select(x => x.LocalId).Distinct().ToList();
        var candidates = candidateIds.Count == 0 && emails.Count == 0
            ? []
            : await TenantContext.Candidate
                .Where(x => candidateIds.Contains(x.Id) || (x.Email != null && emails.Contains(x.Email.ToLower())))
                .OrderBy(x => x.CreatedTimestamp).ThenBy(x => x.Id)
                .ToListAsync();

        return new IntegrationCandidateBatch(TenantContext, clientId, SourceLabel(), references, candidates);
    }

    // ---------- create ----------

    private async Task<IntegrationCandidateModel> Create(Guid clientId, string externalId, Incoming incoming)
    {
        // Match by normalised email (trimmed, lower-case). Several rows can share an email (the staff form allows it), so
        // take the oldest one: deterministic, and the person recruiters have known the longest. Near-matches on name or phone
        // never merge.
        var candidate = await TenantContext.Candidate
            .Where(x => x.Email != null && x.Email.ToLower() == incoming.NormalizedEmail)
            .OrderBy(x => x.CreatedTimestamp).ThenBy(x => x.Id)
            .FirstOrDefaultAsync();

        var matched = candidate != null;
        var candidateChanged = false;

        if (candidate == null)
        {
            candidate = new TenantDataContext.Entity.Candidate
            {
                FirstName = incoming.FirstName,
                LastName = incoming.LastName,
                Email = incoming.Email,
                Phone = incoming.Phone,
            };
            CandidateHomeLocation.Apply(candidate, incoming.HomeCity, incoming.HomeState, incoming.HomePostalCode, ZipCentroids.Shared);
            TenantContext.Candidate.Add(candidate);
        }
        else
        {
            candidateChanged = ApplyProfile(candidate, incoming);
        }

        var reference = new ExternalReference
        {
            IntegrationClientId = clientId,
            EntityType = ExternalEntityTypeConstants.Candidate,
            ExternalId = externalId,
            LocalId = candidate.Id,
            SourceUpdatedAt = incoming.SourceUpdatedAt,
            ClientProfile = incoming.ToProfile(resumeFileName: null),
        };
        TenantContext.ExternalReference.Add(reference);

        // One SaveChanges: a new candidate and its reference stand or fall together (the unique index decides a race).
        await TenantContext.SaveChangesAsync();

        if (!matched)
        {
            // Source is set through the history-writing path CandidateService uses for every source change (spec 6.4).
            await candidateService.SetSource(candidate.Id, new SetCandidateSourceModel { Source = SourceLabel() });
            await auditService.Log(AuditSubjectTypeConstants.Candidate, candidate.Id, AuditActionConstants.Create,
                DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        }
        else if (candidateChanged)
        {
            await auditService.Log(AuditSubjectTypeConstants.Candidate, candidate.Id, AuditActionConstants.Update,
                DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        }

        await auditService.Log(AuditSubjectTypeConstants.ExternalReference, reference.Id, AuditActionConstants.Create,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        return ToModel(reference, matchedExisting: matched, created: true, applied: true);
    }

    // ---------- update ----------

    private async Task<IntegrationCandidateModel> Update(ExternalReference reference, Incoming incoming)
    {
        // Ordering: a payload older than the last accepted one must not roll newer data back. Equal or newer applies (an
        // identical replay changes nothing); a payload without sourceUpdatedAt always applies.
        if (incoming.SourceUpdatedAt.HasValue && reference.SourceUpdatedAt.HasValue
            && incoming.SourceUpdatedAt.Value < reference.SourceUpdatedAt.Value)
        {
            return ToModel(reference, matchedExisting: false, created: false, applied: false);
        }

        var candidate = await TenantContext.Candidate.FirstOrDefaultAsync(x => x.Id == reference.LocalId);
        if (candidate == null)
        {
            // The person is gone (no path deletes a candidate today): drop the dangling link and start over as a first write.
            TenantContext.ExternalReference.Remove(reference);
            await TenantContext.SaveChangesAsync();
            return await Create(reference.IntegrationClientId, reference.ExternalId, incoming);
        }

        var emailChanged = false;

        // Changing the email is allowed unless ANOTHER candidate already has the new one: then nothing is changed at all
        // (recruiters merge by hand).
        if (!string.Equals(candidate.Email?.Trim().ToLowerInvariant(), incoming.NormalizedEmail, StringComparison.Ordinal))
        {
            var taken = await TenantContext.Candidate.AsNoTracking()
                .AnyAsync(x => x.Id != candidate.Id && x.Email != null && x.Email.ToLower() == incoming.NormalizedEmail);
            if (taken)
            {
                throw new ConflictException("email_belongs_to_another_candidate",
                    "Another candidate in this account already has this email address. Nothing was changed; recruiters can merge the two people in HireHub.");
            }

            candidate.Email = incoming.Email;
            emailChanged = true;
        }

        var candidateChanged = ApplyProfile(candidate, incoming) || emailChanged;

        var profile = incoming.ToProfile(reference.ClientProfile?.ResumeFileName);
        if (!Same(reference.ClientProfile, profile))
            reference.ClientProfile = profile;
        if (incoming.SourceUpdatedAt.HasValue)
            reference.SourceUpdatedAt = incoming.SourceUpdatedAt;

        if (TenantContext.ChangeTracker.HasChanges())
            await TenantContext.SaveChangesAsync();

        // Only a real change is audited: a board replays its whole catalogue, and the audit log is a serialised hash chain.
        if (candidateChanged)
        {
            await auditService.Log(AuditSubjectTypeConstants.Candidate, candidate.Id, AuditActionConstants.Update,
                DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        }

        return ToModel(reference, matchedExisting: false, created: false, applied: true);
    }

    // ---------- helpers ----------

    /// <summary>Overwrites name and phone (last write wins across clients). A phone the client left out does NOT clear the
    /// number HireHub holds (conservative: the row is shared with recruiters and other clients). True when a value changed.</summary>
    internal static bool ApplyProfile(TenantDataContext.Entity.Candidate candidate, Incoming incoming)
    {
        var changed = false;

        if (!string.Equals(candidate.FirstName, incoming.FirstName, StringComparison.Ordinal))
        {
            candidate.FirstName = incoming.FirstName;
            changed = true;
        }

        if (!string.Equals(candidate.LastName, incoming.LastName, StringComparison.Ordinal))
        {
            candidate.LastName = incoming.LastName;
            changed = true;
        }

        if (incoming.Phone != null && !string.Equals(candidate.Phone, incoming.Phone, StringComparison.Ordinal))
        {
            candidate.Phone = incoming.Phone;
            changed = true;
        }

        // Chunk 68a: home city / state / ZIP. A field the client left out does not clear what HireHub holds; a given ZIP re-derives the point.
        changed |= CandidateHomeLocation.Merge(candidate, incoming.HomeCity, incoming.HomeState, incoming.HomePostalCode, ZipCentroids.Shared);

        return changed;
    }

    private Guid RequireClientId()
        => clientContext.HasClient
            ? clientContext.ClientId!.Value
            : throw new InvalidOperationException("No integration client is bound to this request.");

    private string SourceLabel()
        => string.IsNullOrWhiteSpace(clientContext.SourceLabel) ? clientContext.Name ?? "Integration" : clientContext.SourceLabel;

    private static CodedNotFoundException NotFound()
        => new("candidate_not_found", "No candidate with this external id exists for this client.");

    private Task<ExternalReference?> FindReference(Guid clientId, string externalId)
        => TenantContext.ExternalReference
            .FirstOrDefaultAsync(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.Candidate && x.ExternalId == externalId);

    private static IntegrationCandidateModel ToModel(ExternalReference reference, bool matchedExisting, bool created, bool applied)
    {
        var profile = reference.ClientProfile ?? new ExternalReferenceProfile();
        return new IntegrationCandidateModel
        {
            CandidateId = reference.LocalId,
            ExternalId = reference.ExternalId,
            FirstName = profile.FirstName,
            LastName = profile.LastName,
            Email = profile.Email,
            Phone = profile.Phone,
            HomeCity = profile.HomeCity,
            HomeState = profile.HomeState,
            HomePostalCode = profile.HomePostalCode,
            MatchedExisting = matchedExisting,
            Created = created,
            Applied = applied,
            HasResume = !string.IsNullOrEmpty(profile.ResumeFileName),
            ResumeFileName = profile.ResumeFileName,
            UpdatedAt = IntegrationTime.ToStoredPrecision(reference.ModifiedTimestamp).AsUtc(),
        };
    }

    private static ExternalReferenceProfile Copy(ExternalReferenceProfile source, string? resumeFileName) => new()
    {
        FirstName = source.FirstName,
        LastName = source.LastName,
        Email = source.Email,
        Phone = source.Phone,
        HomeCity = source.HomeCity,
        HomeState = source.HomeState,
        HomePostalCode = source.HomePostalCode,
        ResumeFileName = resumeFileName,
    };

    internal static bool Same(ExternalReferenceProfile? a, ExternalReferenceProfile b)
        => a != null && a.FirstName == b.FirstName && a.LastName == b.LastName && a.Email == b.Email
           && a.Phone == b.Phone && a.HomeCity == b.HomeCity && a.HomeState == b.HomeState && a.HomePostalCode == b.HomePostalCode && a.ResumeFileName == b.ResumeFileName;

    /// <summary>Checks the upload and returns the content type to store: PDF, DOC or DOCX only, the declared content type and
    /// the file extension must agree, non-empty, at most <see cref="ResumeUploadConstraints.MaxBytes"/>.</summary>
    private static string ValidateResume(UploadIntegrationCandidateResumeModel model)
        => ValidateResume(model.FileBytes, model.FileName, model.ContentType);

    private static string ValidateResume(byte[] fileBytes, string? fileName, string? declaredContentType)
    {
        if (fileBytes.Length == 0)
            throw new RequestValidationException("file", "A resume file is required.");

        if (fileBytes.Length > ResumeUploadConstraints.MaxBytes)
            throw new RequestValidationException("file", $"The resume exceeds the {ResumeUploadConstraints.MaxBytes / (1024 * 1024)} MB limit.");

        var expected = Path.GetExtension(fileName ?? string.Empty).TrimStart('.').ToLowerInvariant() switch
        {
            "pdf" => "application/pdf",
            "doc" => "application/msword",
            "docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            _ => null,
        };

        if (expected == null || !ResumeUploadConstraints.AllowedContentTypes.Contains(declaredContentType ?? string.Empty)
            || !string.Equals(declaredContentType, expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new RequestValidationException("file", "Only PDF, DOC and DOCX resumes are accepted, and the content type must match the file extension.");
        }

        return expected;
    }

    /// <summary>The base name only (no directories), without control characters, at most 300 characters.</summary>
    private static string SafeFileName(string? fileName)
    {
        var name = Path.GetFileName((fileName ?? string.Empty).Replace('\\', '/'));
        name = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (name.Length == 0)
            name = "resume";
        return name.Length > TenantDataContext.Entity.Candidate.MaxLengthValues.ResumeFileName
            ? name[..TenantDataContext.Entity.Candidate.MaxLengthValues.ResumeFileName]
            : name;
    }

    /// <summary>The trimmed, validated request.</summary>
    internal sealed record Incoming(string FirstName, string LastName, string Email, string? Phone, string? HomeCity, string? HomeState, string? HomePostalCode, DateTime? SourceUpdatedAt)
    {
        public string NormalizedEmail => Email.ToLowerInvariant();

        public static Incoming From(UpsertIntegrationCandidateModel model) => new(
            model.FirstName.Trim(),
            model.LastName.Trim(),
            model.Email.Trim(),
            model.Phone.TrimToNull(),
            model.HomeCity.TrimToNull(),
            model.HomeState.TrimToNull()?.ToUpperInvariant(),
            UsZip.Normalize(model.HomePostalCode),
            model.SourceUpdatedAt.HasValue ? IntegrationTime.ToUtc(model.SourceUpdatedAt.Value) : null);

        public ExternalReferenceProfile ToProfile(string? resumeFileName) => new()
        {
            FirstName = FirstName,
            LastName = LastName,
            Email = Email,
            Phone = Phone,
            HomeCity = HomeCity,
            HomeState = HomeState,
            HomePostalCode = HomePostalCode,
            ResumeFileName = resumeFileName,
        };
    }
}

/// <summary>The staged candidate writes of one batch of applications (see <see cref="IIntegrationCandidateBatch"/>): the same rules as
/// <see cref="IntegrationCandidateService"/>'s single upsert, applied to what the batch loaded once.</summary>
internal sealed class IntegrationCandidateBatch : IIntegrationCandidateBatch
{
    private readonly TenantDataContext.TenantDataContext _context;
    private readonly Guid _clientId;
    private readonly string _sourceLabel;
    private readonly Dictionary<string, ExternalReference> _references;
    private readonly Dictionary<Guid, TenantDataContext.Entity.Candidate> _candidates;
    // Candidates by lower-cased email, oldest first (the one a first write is matched to).
    private readonly Dictionary<string, List<TenantDataContext.Entity.Candidate>> _byEmail = new(StringComparer.Ordinal);
    private readonly List<AuditLogEntry> _audits = [];

    public IntegrationCandidateBatch(TenantDataContext.TenantDataContext context, Guid clientId, string sourceLabel,
        IEnumerable<ExternalReference> references, IEnumerable<TenantDataContext.Entity.Candidate> candidates)
    {
        _context = context;
        _clientId = clientId;
        _sourceLabel = sourceLabel;
        _references = references.ToDictionary(x => x.ExternalId, StringComparer.Ordinal);
        _candidates = candidates.ToDictionary(x => x.Id);
        LoadedCandidateIds = _candidates.Keys.ToList();
        foreach (var candidate in candidates.Where(x => x.Email != null))
            IndexEmail(candidate, candidate.Email!);
    }

    public IReadOnlyList<AuditLogEntry> Audits => _audits;

    public ExternalReference? Reference(string externalId) => _references.GetValueOrDefault(externalId);

    public TenantDataContext.Entity.Candidate? CandidateById(Guid candidateId) => _candidates.GetValueOrDefault(candidateId);

    public IReadOnlyCollection<Guid> LoadedCandidateIds { get; }

    public IntegrationCandidateStageResult StageUpsert(string externalId, UpsertIntegrationCandidateModel model)
    {
        var incoming = IntegrationCandidateService.Incoming.From(model);
        return _references.TryGetValue(externalId, out var reference) ? StageUpdate(reference, incoming) : StageCreate(externalId, incoming);
    }

    private IntegrationCandidateStageResult StageCreate(string externalId, IntegrationCandidateService.Incoming incoming)
    {
        // Match by normalised email: the oldest row wins (same rule as the single route); near-matches never merge.
        var candidate = _byEmail.TryGetValue(incoming.NormalizedEmail, out var sameEmail) ? sameEmail.FirstOrDefault() : null;
        var matched = candidate != null;
        var candidateChanged = false;

        if (candidate == null)
        {
            candidate = new TenantDataContext.Entity.Candidate
            {
                FirstName = incoming.FirstName,
                LastName = incoming.LastName,
                Email = incoming.Email,
                Phone = incoming.Phone,
            };
            CandidateHomeLocation.Apply(candidate, incoming.HomeCity, incoming.HomeState, incoming.HomePostalCode, ZipCentroids.Shared);
            _context.Candidate.Add(candidate);
            _candidates[candidate.Id] = candidate;
            IndexEmail(candidate, incoming.Email);

            // The source goes through the history shape CandidateService.SetSource writes: a first history row, no previous one to close.
            candidate.Source = _sourceLabel;
            _context.CandidateSourceHistory.Add(new TenantDataContext.Entity.CandidateSourceHistory
            {
                CandidateId = candidate.Id,
                Source = _sourceLabel,
                ValidFrom = DateTime.UtcNow,
                ValidTo = null,
            });
        }
        else
        {
            candidateChanged = IntegrationCandidateService.ApplyProfile(candidate, incoming);
        }

        var reference = new ExternalReference
        {
            IntegrationClientId = _clientId,
            EntityType = ExternalEntityTypeConstants.Candidate,
            ExternalId = externalId,
            LocalId = candidate.Id,
            SourceUpdatedAt = incoming.SourceUpdatedAt,
            ClientProfile = incoming.ToProfile(resumeFileName: null),
        };
        _context.ExternalReference.Add(reference);
        _references[externalId] = reference;

        if (!matched)
            Audit(AuditSubjectTypeConstants.Candidate, candidate.Id, AuditActionConstants.Create);
        else if (candidateChanged)
            Audit(AuditSubjectTypeConstants.Candidate, candidate.Id, AuditActionConstants.Update);
        Audit(AuditSubjectTypeConstants.ExternalReference, reference.Id, AuditActionConstants.Create);

        return new IntegrationCandidateStageResult(candidate.Id, Created: true, MatchedExisting: matched, Applied: true);
    }

    private IntegrationCandidateStageResult StageUpdate(ExternalReference reference, IntegrationCandidateService.Incoming incoming)
    {
        // Ordering: a payload older than the last accepted one must not roll newer data back.
        if (incoming.SourceUpdatedAt.HasValue && reference.SourceUpdatedAt.HasValue
            && incoming.SourceUpdatedAt.Value < reference.SourceUpdatedAt.Value)
        {
            return new IntegrationCandidateStageResult(reference.LocalId, Created: false, MatchedExisting: false, Applied: false);
        }

        if (!_candidates.TryGetValue(reference.LocalId, out var candidate))
        {
            // The person is gone: drop the dangling link and start over as a first write.
            _context.ExternalReference.Remove(reference);
            _references.Remove(reference.ExternalId);
            return StageCreate(reference.ExternalId, incoming);
        }

        var emailChanged = false;
        if (!string.Equals(candidate.Email?.Trim().ToLowerInvariant(), incoming.NormalizedEmail, StringComparison.Ordinal))
        {
            var taken = _byEmail.TryGetValue(incoming.NormalizedEmail, out var holders) && holders.Any(x => x.Id != candidate.Id);
            if (taken)
            {
                throw new ConflictException("email_belongs_to_another_candidate",
                    "Another candidate in this account already has this email address. Nothing was changed; recruiters can merge the two people in HireHub.");
            }

            if (candidate.Email != null && _byEmail.TryGetValue(candidate.Email.ToLowerInvariant(), out var previous))
                previous.Remove(candidate);

            candidate.Email = incoming.Email;
            IndexEmail(candidate, incoming.Email);
            emailChanged = true;
        }

        var candidateChanged = IntegrationCandidateService.ApplyProfile(candidate, incoming) || emailChanged;

        var profile = incoming.ToProfile(reference.ClientProfile?.ResumeFileName);
        if (!IntegrationCandidateService.Same(reference.ClientProfile, profile))
            reference.ClientProfile = profile;
        if (incoming.SourceUpdatedAt.HasValue)
            reference.SourceUpdatedAt = incoming.SourceUpdatedAt;

        // Only a real change is audited (a board replays its whole catalogue).
        if (candidateChanged)
            Audit(AuditSubjectTypeConstants.Candidate, candidate.Id, AuditActionConstants.Update);

        return new IntegrationCandidateStageResult(candidate.Id, Created: false, MatchedExisting: false, Applied: true);
    }

    private void IndexEmail(TenantDataContext.Entity.Candidate candidate, string email)
    {
        var key = email.ToLowerInvariant();
        if (!_byEmail.TryGetValue(key, out var list))
            _byEmail[key] = list = [];
        list.Add(candidate);
    }

    private void Audit(AuditSubjectTypeConstants subject, Guid subjectId, AuditActionConstants action)
        => _audits.Add(new AuditLogEntry(subject, subjectId, action, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting));
}
