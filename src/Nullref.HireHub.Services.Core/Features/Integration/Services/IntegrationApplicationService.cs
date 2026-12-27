using Microsoft.Extensions.Logging;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Application.Services;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Models;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Models;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.Integration.Utilities;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;
using Nullref.HireHub.Services.Core.Features.Job.Utilities;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Features.PublicCareerSite.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using ExternalReference = Nullref.HireHub.DataStorage.TenantDataContext.Entity.ExternalReference;

namespace Nullref.HireHub.Services.Core.Features.Integration.Services;

public interface IIntegrationApplicationService
{
    /// <summary>Submits (201) an application under the client's own <paramref name="externalId"/> (INTEGRATION-API-SPEC.md 6.5),
    /// create-once: the same request again returns the stored application (200); the same id for another candidate or job is
    /// 409 <c>application_external_id_conflict</c>. Not a command and not an HTTP route: the Integration API is batch-only for writes, so this
    /// is the internal building block <see cref="UpsertBatch"/> falls back to (and what the service tests drive).</summary>
    Task<IntegrationApplicationModel> Upsert(string externalId, UpsertIntegrationApplicationModel model);

    /// <summary>Up to <see cref="BatchUpsertIntegrationApplicationsModel.MaxItems"/> applications, each exactly as <see cref="Upsert"/> would apply it, in
    /// order, but set-based: the existing applications, jobs, candidates, users, blocklist, live applications and pipeline stages are read once for the
    /// whole batch, the integrity heuristics, audit entries and notifications are batched, and everything is written in ONE save. Items are independent:
    /// one the single route would refuse comes back <c>Failed</c> with the same code and the others still apply (an application may use a candidate an
    /// earlier item sent inline). An application id that already exists comes back <c>Ignored</c> with the stored application, like the single route's replay.</summary>
    [CommandMethod]
    Task<IntegrationApplicationBatchResultModel> UpsertBatch(BatchUpsertIntegrationApplicationsModel model);

    /// <summary>The application's current status. Any other client's id, or an unknown one: 404 <c>application_not_found</c>.</summary>
    [QueryMethod]
    Task<IntegrationApplicationModel> Get(string externalId);

    /// <summary>This client's applications as a change feed, oldest change first.</summary>
    [QueryMethod]
    Task<IntegrationFeedModel<IntegrationApplicationModel>> List(ListIntegrationApplicationsModel query);

    /// <summary>The candidate withdrew on the board: moves the ticket to the pipeline's first Withdrawn stage. An application
    /// that is already over (hired, rejected, withdrawn) is returned unchanged. Not a command and not an HTTP route: the Integration API is
    /// batch-only for writes, so this is the internal building block <see cref="WithdrawBatch"/> applies per item.</summary>
    Task<IntegrationApplicationModel> Withdraw(string externalId, WithdrawIntegrationApplicationModel model);

    /// <summary>Up to <see cref="IntegrationApplicationWithdrawBatchModel.MaxItems"/> withdrawals (<c>POST /applications:withdraw</c>), each exactly as
    /// <see cref="Withdraw"/> would apply it, in order. Items are independent: one the single operation would refuse comes back <c>Failed</c> with the
    /// same code (<c>application_not_found</c>, <c>no_withdrawn_stage</c>, <c>withdraw_blocked</c>, <c>validation_failed</c>, <c>duplicate_in_batch</c>) and the
    /// others still apply. An application moved to its Withdrawn stage comes back <c>Updated</c>; one that is already hired, rejected or withdrawn comes back
    /// <c>Ignored</c> with the stored application and nothing written. Always returns one result per item, in order.</summary>
    [CommandMethod]
    Task<IntegrationApplicationBatchResultModel> WithdrawBatch(IntegrationApplicationWithdrawBatchModel model);
}

/// <summary>
/// The applications an integration client submits (Chunk 46e, INTEGRATION-API-SPEC.md 6.5). The caller is ALWAYS
/// <see cref="IIntegrationClientContextService"/>, never the request body, and every lookup goes through the client's own
/// application <see cref="ExternalReference"/> AND <c>Ticket.IntegrationClientId</c>: a ticket a recruiter, the career site or
/// another client created is indistinguishable from an unknown id (404 <c>application_not_found</c>).
///
/// The ticket is built by hand, like the public apply (<see cref="AnonymousApplicationService"/>), in ONE save with its first
/// stage transition (no actor, automated) and its reference, never through <see cref="ITicketService.Create"/> which fires the
/// <c>TicketCreated</c> automation: no automation fires for integration traffic (owner decision 2026-09-29), and
/// <c>AutomationTriggerService</c> also refuses to fire for any ticket that has an integration client. The IP address is never
/// used: every request from a board comes from the board's server, so the blocklist's IpAddress entries and the IP-velocity
/// heuristic are skipped; the email blocklist (403 <c>blocked</c>) still applies and the other heuristics only flag the ticket.
/// </summary>
[ScopedLifetime]
public class IntegrationApplicationService(
    IServiceConfiguration serviceConfiguration,
    IIntegrationClientContextService clientContext,
    IIntegrationCandidateService candidateService,
    IIntegrationApplicationViewBuilder viewBuilder,
    IApplicationIntegrityService applicationIntegrityService,
    ITicketService ticketService,
    IAuditService auditService,
    IIntegrationUserResolver userResolver,
    INotificationEvents? notificationEvents)
    : ServiceBase(serviceConfiguration), IIntegrationApplicationService
{
    public async Task<IntegrationApplicationModel> Upsert(string externalId, UpsertIntegrationApplicationModel model)
    {
        var clientId = RequireClientId();
        IntegrationExternalId.EnsureValid(externalId);
        model.Validate();
        model.Candidate?.Validate();

        var referencedCandidateId = model.CandidateExternalId?.Trim() ?? model.Candidate!.ExternalId;
        var jobExternalId = model.JobExternalId?.Trim();

        // A replay: an application already accepted under this id is returned as it is stored, before the rules that could have
        // changed since (the job cancelled, a question added, a blocklist entry) are asked again. Same candidate and job = 200;
        // anything else = 409. Nothing is written, not even the inline candidate.
        var existing = await FindReference(clientId, externalId);
        if (existing != null)
            return await Replay(clientId, existing, referencedCandidateId, jobExternalId, model.PostingId);

        // Rule 1: the job.
        var job = await ResolveJob(clientId, jobExternalId, model.PostingId);

        // The assignee (M20), resolved before anything is written: an unknown or deactivated user refuses the whole push.
        var assigneeUserId = await userResolver.ResolveOptional("externalAssigneeUserId", model.ExternalAssigneeUserId);

        // Rule 2: screener answers.
        await CheckAnswers(job, model, ownJob: jobExternalId != null);

        // Rule 3: the spam blocklist (email and email domain; never the IP), before any candidate row is touched.
        var candidateEmails = await ResolveEmailsForBlocklist(clientId, model);
        foreach (var email in candidateEmails)
        {
            if (await applicationIntegrityService.IsBlocklisted(email, ipAddress: null))
            {
                await auditService.Log(AuditSubjectTypeConstants.ApplicationIntegrityBlock, Guid.Empty, AuditActionConstants.Create,
                    DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting, AuditResultConstants.Denied);
                throw new CodedForbiddenException("blocked", "This application was refused.");
            }
        }

        // The candidate: an inline one is upserted exactly as PUT /candidates would (matching by email, last write wins).
        Guid candidateId;
        if (model.Candidate != null)
            candidateId = (await candidateService.Upsert(model.Candidate.ExternalId, model.Candidate)).CandidateId;
        else
            candidateId = (await FindCandidateReference(clientId, referencedCandidateId) ?? throw CandidateNotFound()).LocalId;

        var candidate = await TenantContext.Candidate.AsNoTracking().FirstOrDefaultAsync(x => x.Id == candidateId)
            ?? throw CandidateNotFound();

        // Rule 5: one live application (Active or OnHold stage) per candidate and job, whoever created the other one. Only
        // this client's own ticket is named: the id of a recruiter's, the career site's or another client's ticket is not the
        // client's to know.
        var live = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.CandidateId == candidateId && x.JobId == job.Id
                && (x.CurrentStage!.Kind == StageKindConstants.Active || x.CurrentStage!.Kind == StageKindConstants.OnHold))
            .OrderBy(x => x.CreatedTimestamp).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.IntegrationClientId })
            .FirstOrDefaultAsync();
        if (live != null)
        {
            // A concurrent request for THIS SAME externalId (a board retrying while its first call is still in flight) may have
            // committed between the replay check above and here: its ticket is then the "live" one, and this request is a replay
            // of it, not a duplicate. (Found on a real Postgres 16 with 8 parallel identical requests.)
            var raced = await FindReference(clientId, externalId);
            if (raced != null)
                return await Replay(clientId, raced, referencedCandidateId, jobExternalId, model.PostingId);

            throw new ConflictException("duplicate_application",
                "This candidate already has a live application for this job.",
                live.IntegrationClientId == clientId ? new Dictionary<string, object?> { ["existingApplicationId"] = live.Id } : null);
        }

        // Rule 6: the ticket, on the pipeline's first stage, exactly like the public apply.
        var firstStage = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.PipelineId == job.PipelineId)
            .OrderBy(x => x.Ordinal)
            .FirstOrDefaultAsync()
            ?? throw new InvalidOperationException($"{nameof(Upsert)}: pipeline {job.PipelineId} has no stages; job {job.Id} cannot accept candidates.");

        var occurredAt = DateTime.UtcNow;
        var appliedAt = model.AppliedAt.HasValue ? IntegrationTime.ToUtc(model.AppliedAt.Value) : occurredAt;

        var ticket = new TenantDataContext.Entity.Ticket
        {
            Title = Truncate($"{candidate.FirstName} {candidate.LastName}".Trim(), TenantDataContext.Entity.Ticket.MaxLengthValues.Title),
            CandidateId = candidateId,
            JobId = job.Id,
            CurrentStageId = firstStage.Id,
            CurrentStageEnteredAt = occurredAt,
            PortalToken = OpaqueTokenGenerator.Generate(),
            CustomFieldValues = model.Answers.Count == 0
                ? []
                : model.Answers.ToDictionary(x => x.Key, x => string.IsNullOrWhiteSpace(x.Value) ? null : x.Value),
            IntegrationClientId = clientId,
            AssignedToUserId = assigneeUserId,
            Source = BuildSource(model.Source),
            ExternalSubmission = new TenantDataContext.Entity.TicketExternalSubmission
            {
                CoverLetter = model.CoverLetter.TrimToNull(),
                SubmittedAt = appliedAt,
                SupplementalAnswers = model.SupplementalAnswers
                    .Select(x => new TenantDataContext.Entity.TicketExternalAnswer { Question = x.Question.Trim(), Answer = x.Answer?.Trim() ?? string.Empty })
                    .ToList(),
            },
        };
        TenantContext.Ticket.Add(ticket);

        // No actor, automated: a system-created ticket's first transition (same as the public apply).
        TenantContext.TicketStageTransition.Add(new TenantDataContext.Entity.TicketStageTransition
        {
            TicketId = ticket.Id,
            FromStageId = null,
            ToStageId = firstStage.Id,
            OccurredAt = occurredAt,
            ActorUserId = null,
            WasSkipped = false,
            IsAutomated = true,
        });

        // Soft flags only, never a block; ipAddress null skips the IP-velocity heuristic (see the class comment).
        var flagReason = await applicationIntegrityService.EvaluateHeuristics(candidateId, job.Id, candidate.Email, candidate.Phone, ipAddress: null);
        if (flagReason != null)
        {
            ticket.IntegrityFlagged = true;
            ticket.IntegrityFlagReason = flagReason;
        }

        var reference = new ExternalReference
        {
            IntegrationClientId = clientId,
            EntityType = ExternalEntityTypeConstants.Application,
            ExternalId = externalId,
            LocalId = ticket.Id,
        };
        TenantContext.ExternalReference.Add(reference);

        try
        {
            // One SaveChanges: the ticket, its first transition and the client's id for it stand or fall together.
            await TenantContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Lost a race with a concurrent create of the same (client, externalId): the unique index refused it and rolled the
            // ticket back. Continue as a replay of the winner's row.
            TenantContext.ChangeTracker.Clear();
            var winner = await FindReference(clientId, externalId);
            if (winner == null)
                throw;
            return await Replay(clientId, winner, referencedCandidateId, jobExternalId, model.PostingId);
        }

        await auditService.Log(AuditSubjectTypeConstants.Ticket, ticket.Id, AuditActionConstants.Create,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        await auditService.Log(AuditSubjectTypeConstants.ExternalReference, reference.Id, AuditActionConstants.Create,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        // Mobile inbox: the job's owners hear about the new applicant (never throws).
        if (notificationEvents != null)
            await notificationEvents.TicketCreated(ticket.Id);

        var view = await viewBuilder.Build(clientId, [ticket]);
        var created = view.Single();
        created.Created = true;
        return created;
    }

    public async Task<IntegrationApplicationBatchResultModel> UpsertBatch(BatchUpsertIntegrationApplicationsModel model)
    {
        var clientId = RequireClientId();
        model.ValidateEnvelope();

        var items = model.Items;
        var results = new IntegrationApplicationBatchItemResultModel?[items.Count];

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
                item.Candidate?.Validate();
                entries.Add(new BatchEntry(i, externalId, item, item.CandidateExternalId?.Trim() ?? item.Candidate!.ExternalId, item.JobExternalId?.Trim()));
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                results[i] = FailedItem(externalId, ex);
            }
        }

        if (entries.Count > 0)
            await ApplyBatch(clientId, entries, results);

        return new IntegrationApplicationBatchResultModel
        {
            Items = results.Select(x => x!).ToList(),
            Succeeded = results.Count(x => x!.Status != IntegrationBatchItemStatusConstants.Failed),
            Failed = results.Count(x => x!.Status == IntegrationBatchItemStatusConstants.Failed),
        };
    }

    /// <summary>The valid items of a batch: everything they need is read once, every item is decided in order on what was read (a refused item
    /// stages nothing of its own), the integrity heuristics run once over the new applications, ONE save writes the lot, and the audit entries, the
    /// notification and the answers are batched after it.</summary>
    private async Task ApplyBatch(Guid clientId, List<BatchEntry> entries, IntegrationApplicationBatchItemResultModel?[] results)
    {
        // 2. Applications that already exist under their id are replays: decided first and never written, like the single route.
        var externalIds = entries.Select(x => x.ExternalId).ToList();
        var appRefs = (await TenantContext.ExternalReference.AsNoTracking()
                .Where(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.Application && externalIds.Contains(x.ExternalId))
                .ToListAsync())
            .ToDictionary(x => x.ExternalId, StringComparer.Ordinal);
        var replayTicketIds = appRefs.Values.Select(x => x.LocalId).ToList();
        var replayTickets = replayTicketIds.Count == 0
            ? new Dictionary<Guid, TenantDataContext.Entity.Ticket>()
            : await TenantContext.Ticket.AsNoTracking().Where(x => replayTicketIds.Contains(x.Id) && x.IntegrationClientId == clientId).ToDictionaryAsync(x => x.Id);
        var fresh = entries.Where(x => !appRefs.ContainsKey(x.ExternalId)).ToList();

        // 3. The jobs: this client's own (with their status: a Cancelled one takes no applications) and the HireHub postings named by id.
        var jobExternalIds = entries.Where(x => x.JobExternalId != null).Select(x => x.JobExternalId!).Distinct(StringComparer.Ordinal).ToList();
        var ownJobs = jobExternalIds.Count == 0
            ? new Dictionary<string, TenantDataContext.Entity.Job>(StringComparer.Ordinal)
            : (await TenantContext.Job.AsNoTracking()
                    .Where(x => x.IntegrationClientId == clientId && jobExternalIds.Contains(x.ExternalId!))
                    .ToListAsync())
                .ToDictionary(x => x.ExternalId!, StringComparer.Ordinal);
        var statuses = ownJobs.Count == 0
            ? new Dictionary<Guid, IntegrationJobStatusConstants>()
            : await IntegrationJobStatusResolver.Load(TenantContext, ownJobs.Values.Select(x => x.Id).ToList());

        var postingIds = fresh.Where(x => x.Item.PostingId.HasValue).Select(x => x.Item.PostingId!.Value).Distinct().ToList();
        var postingJobs = postingIds.Count == 0 || !clientContext.CanReadPostings
            ? new Dictionary<Guid, TenantDataContext.Entity.Job>()
            : await TenantContext.Job.AsNoTracking().Where(PublicJobVisibility.IsVisible).Where(x => postingIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        var postingJobIds = postingJobs.Keys.ToList();
        var questions = postingJobIds.Count == 0
            ? new Dictionary<Guid, List<BatchQuestion>>()
            : (await TenantContext.JobCustomField.AsNoTracking()
                    .Where(x => postingJobIds.Contains(x.JobId) && !x.CustomField!.IsConfidential)
                    .Select(x => new { x.JobId, Id = x.CustomFieldId, x.CustomField!.Name, IsRequired = x.IsRequiredOverride ?? x.CustomField!.IsRequired })
                    .ToListAsync())
                .GroupBy(x => x.JobId)
                .ToDictionary(g => g.Key, g => g.Select(x => new BatchQuestion(x.Id, x.Name, x.IsRequired)).ToList());

        var allJobs = ownJobs.Values.Concat(postingJobs.Values).ToList();
        var pipelineIds = allJobs.Select(x => x.PipelineId).Distinct().ToList();
        var firstStages = pipelineIds.Count == 0
            ? new Dictionary<Guid, TenantDataContext.Entity.PipelineStage>()
            : (await TenantContext.PipelineStage.AsNoTracking().Where(x => pipelineIds.Contains(x.PipelineId)).OrderBy(x => x.Ordinal).ToListAsync())
                .GroupBy(x => x.PipelineId).ToDictionary(g => g.Key, g => g.First());

        // 4. The people: the assignees named by the client's own user ids.
        var assigneeIds = fresh.Where(x => x.Item.ExternalAssigneeUserId != null).Select(x => x.Item.ExternalAssigneeUserId!.Trim()).Distinct(StringComparer.Ordinal).ToList();
        var users = assigneeIds.Count == 0
            ? new Dictionary<string, ResolvedIntegrationUser>(StringComparer.Ordinal)
            : await userResolver.Lookup(assigneeIds);

        // 5. The candidates (set-based, tracked: the inline ones are staged on them), then the blocklist for every address involved, then the
        // applications that are live for the candidates and jobs of the batch.
        var candidateBatch = await candidateService.BeginBatch(
            entries.Select(x => x.CandidateExternalId).ToList(),
            fresh.Where(x => x.Item.Candidate != null).Select(x => x.Item.Candidate!.Email).ToList());

        var emails = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in fresh)
        {
            if (entry.Item.Candidate != null)
            {
                emails.Add(entry.Item.Candidate.Email.Trim());
            }
            else if (candidateBatch.Reference(entry.CandidateExternalId) is { } reference)
            {
                emails.Add(reference.ClientProfile?.Email ?? string.Empty);
                emails.Add(candidateBatch.CandidateById(reference.LocalId)?.Email ?? string.Empty);
            }
        }
        var blocked = await applicationIntegrityService.BlockedEmails(emails.Where(x => !string.IsNullOrWhiteSpace(x)).ToList());

        var knownCandidateIds = candidateBatch.LoadedCandidateIds.ToList();
        var jobIds = allJobs.Select(x => x.Id).ToList();
        var liveTickets = knownCandidateIds.Count == 0 || jobIds.Count == 0
            ? new Dictionary<(Guid CandidateId, Guid JobId), LiveTicket>()
            : (await TenantContext.Ticket.AsNoTracking()
                    .Where(x => knownCandidateIds.Contains(x.CandidateId) && jobIds.Contains(x.JobId)
                        && (x.CurrentStage!.Kind == StageKindConstants.Active || x.CurrentStage!.Kind == StageKindConstants.OnHold))
                    .OrderBy(x => x.CreatedTimestamp).ThenBy(x => x.Id)
                    .Select(x => new { x.Id, x.CandidateId, x.JobId, x.IntegrationClientId })
                    .ToListAsync())
                .GroupBy(x => (x.CandidateId, x.JobId))
                .ToDictionary(g => g.Key, g => new LiveTicket(g.First().Id, g.First().IntegrationClientId));

        // 6. Decide every item, in order, on what was read. The candidate steps stage on the change tracker; the ticket is built but not added yet.
        var replays = new List<(BatchEntry Entry, TenantDataContext.Entity.Ticket Ticket)>();
        var pending = new List<PendingApplication>();
        var audits = new List<AuditLogEntry>();

        foreach (var entry in entries)
        {
            try
            {
                if (appRefs.TryGetValue(entry.ExternalId, out var existingReference))
                {
                    replays.Add((entry, ReplayTicket(existingReference, entry, replayTickets, ownJobs, candidateBatch)));
                    continue;
                }

                var item = entry.Item;

                // Rule 1: the job. Then the assignee, the screener answers and the blocklist, all before a candidate row is touched.
                var job = ResolveJobFrom(clientId, entry, ownJobs, statuses, postingJobs);
                var assigneeUserId = item.ExternalAssigneeUserId == null
                    ? (Guid?)null
                    : userResolver.ResolveFrom("externalAssigneeUserId", [item.ExternalAssigneeUserId], users).Single();
                CheckAnswersFrom(job, item, ownJob: entry.JobExternalId != null, questions);

                foreach (var email in BlocklistEmails(entry, candidateBatch))
                {
                    if (blocked.Contains(email.Trim().ToLowerInvariant()))
                    {
                        audits.Add(new AuditLogEntry(AuditSubjectTypeConstants.ApplicationIntegrityBlock, Guid.Empty, AuditActionConstants.Create,
                            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting, AuditResultConstants.Denied));
                        throw new CodedForbiddenException("blocked", "This application was refused.");
                    }
                }

                // The candidate: an inline one is upserted exactly as PUT /candidates would; it stays staged even if a later rule refuses this application.
                Guid candidateId;
                if (item.Candidate != null)
                    candidateId = candidateBatch.StageUpsert(item.Candidate.ExternalId, item.Candidate).CandidateId;
                else
                    candidateId = (candidateBatch.Reference(entry.CandidateExternalId) ?? throw CandidateNotFound()).LocalId;

                var candidate = candidateBatch.CandidateById(candidateId) ?? throw CandidateNotFound();

                // Rule 5: one live application per candidate and job, whoever created the other one (including an earlier item of this batch).
                if (liveTickets.TryGetValue((candidateId, job.Id), out var live))
                {
                    throw new ConflictException("duplicate_application",
                        "This candidate already has a live application for this job.",
                        live.IntegrationClientId == clientId ? new Dictionary<string, object?> { ["existingApplicationId"] = live.Id } : null);
                }

                // Rule 6: the ticket, on the pipeline's first stage, exactly like the single route.
                var firstStage = firstStages.GetValueOrDefault(job.PipelineId)
                    ?? throw new InvalidOperationException($"{nameof(Upsert)}: pipeline {job.PipelineId} has no stages; job {job.Id} cannot accept candidates.");

                var occurredAt = DateTime.UtcNow;
                var appliedAt = item.AppliedAt.HasValue ? IntegrationTime.ToUtc(item.AppliedAt.Value) : occurredAt;

                var ticket = new TenantDataContext.Entity.Ticket
                {
                    Title = Truncate($"{candidate.FirstName} {candidate.LastName}".Trim(), TenantDataContext.Entity.Ticket.MaxLengthValues.Title),
                    CandidateId = candidateId,
                    JobId = job.Id,
                    CurrentStageId = firstStage.Id,
                    CurrentStageEnteredAt = occurredAt,
                    PortalToken = OpaqueTokenGenerator.Generate(),
                    CustomFieldValues = item.Answers.Count == 0
                        ? []
                        : item.Answers.ToDictionary(x => x.Key, x => string.IsNullOrWhiteSpace(x.Value) ? null : x.Value),
                    IntegrationClientId = clientId,
                    AssignedToUserId = assigneeUserId,
                    Source = BuildSource(item.Source),
                    ExternalSubmission = new TenantDataContext.Entity.TicketExternalSubmission
                    {
                        CoverLetter = item.CoverLetter.TrimToNull(),
                        SubmittedAt = appliedAt,
                        SupplementalAnswers = item.SupplementalAnswers
                            .Select(x => new TenantDataContext.Entity.TicketExternalAnswer { Question = x.Question.Trim(), Answer = x.Answer?.Trim() ?? string.Empty })
                            .ToList(),
                    },
                };

                pending.Add(new PendingApplication(entry, ticket, job.Id, candidateId, candidate.Email, candidate.Phone, firstStage.Id, occurredAt));

                // The next item of the batch sees this application as the live one, as it would after a commit.
                if (firstStage.Kind is StageKindConstants.Active or StageKindConstants.OnHold)
                    liveTickets[(candidateId, job.Id)] = new LiveTicket(ticket.Id, clientId);
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                // Everything an item can be refused for is decided before it adds its ticket; a candidate it staged first stays, as in the single route.
                results[entry.Index] = FailedItem(entry.ExternalId, ex);
            }
        }

        // 7. Soft integrity flags for the new applications, evaluated once in order (each counts the ones before it, as if committed), then stage them.
        var createdTickets = new List<TenantDataContext.Entity.Ticket>();
        if (pending.Count > 0)
        {
            var reasons = await applicationIntegrityService.EvaluateHeuristicsBatch(
                pending.Select(x => new ApplicationHeuristicInput(x.Ticket.Id, x.CandidateId, x.JobId, x.Email, x.Phone)).ToList());

            audits.AddRange(candidateBatch.Audits);

            foreach (var application in pending)
            {
                var ticket = application.Ticket;
                if (reasons.GetValueOrDefault(ticket.Id) is { } flagReason)
                {
                    ticket.IntegrityFlagged = true;
                    ticket.IntegrityFlagReason = flagReason;
                }

                TenantContext.Ticket.Add(ticket);
                TenantContext.TicketStageTransition.Add(new TenantDataContext.Entity.TicketStageTransition
                {
                    TicketId = ticket.Id,
                    FromStageId = null,
                    ToStageId = application.FirstStageId,
                    OccurredAt = application.OccurredAt,
                    ActorUserId = null,
                    WasSkipped = false,
                    IsAutomated = true,
                });

                var reference = new ExternalReference
                {
                    IntegrationClientId = clientId,
                    EntityType = ExternalEntityTypeConstants.Application,
                    ExternalId = application.Entry.ExternalId,
                    LocalId = ticket.Id,
                };
                TenantContext.ExternalReference.Add(reference);

                audits.Add(new AuditLogEntry(AuditSubjectTypeConstants.Ticket, ticket.Id, AuditActionConstants.Create, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting));
                audits.Add(new AuditLogEntry(AuditSubjectTypeConstants.ExternalReference, reference.Id, AuditActionConstants.Create, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting));
                createdTickets.Add(ticket);
            }
        }
        else
        {
            audits.AddRange(candidateBatch.Audits);
        }

        // 8. One save for the whole batch. If it is refused (a concurrent create of the same id, a database constraint), nothing was written,
        // and the items go one by one through the single route, which resolves a race and pins a real failure on its item.
        if (TenantContext.ChangeTracker.HasChanges())
        {
            try
            {
                await TenantContext.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                TenantContext.ChangeTracker.Clear();
                await ApplyOneByOne(entries, results);
                return;
            }
        }

        if (audits.Count > 0)
            await auditService.LogMany(audits);

        // Mobile inbox: the owners of the jobs hear about the new applicants, one notification per job (never throws).
        if (notificationEvents != null && createdTickets.Count > 0)
            await notificationEvents.TicketsCreated(createdTickets.Select(x => x.Id).ToList());

        // 9. The answers: one view build for every created and replayed application.
        var views = createdTickets.Count + replays.Count == 0
            ? new Dictionary<Guid, IntegrationApplicationModel>()
            : (await viewBuilder.Build(clientId, createdTickets.Concat(replays.Select(x => x.Ticket)).ToList())).ToDictionary(x => x.Id);

        foreach (var application in pending)
        {
            var view = views[application.Ticket.Id];
            view.Created = true;
            results[application.Entry.Index] = new IntegrationApplicationBatchItemResultModel
            {
                ExternalId = application.Entry.ExternalId,
                Status = IntegrationBatchItemStatusConstants.Created,
                Application = view,
            };
        }

        foreach (var (entry, ticket) in replays)
        {
            results[entry.Index] = views.TryGetValue(ticket.Id, out var view)
                ? new IntegrationApplicationBatchItemResultModel { ExternalId = entry.ExternalId, Status = IntegrationBatchItemStatusConstants.Ignored, Application = view }
                : FailedItem(entry.ExternalId, NotFound());
        }
    }

    /// <summary>The slow, exact path: each item through <see cref="Upsert"/>, as if it had been its own request.</summary>
    private async Task ApplyOneByOne(IEnumerable<BatchEntry> entries, IntegrationApplicationBatchItemResultModel?[] results)
    {
        foreach (var entry in entries)
        {
            try
            {
                var application = await Upsert(entry.ExternalId, entry.Item);
                results[entry.Index] = new IntegrationApplicationBatchItemResultModel
                {
                    ExternalId = entry.ExternalId,
                    Status = application.Created ? IntegrationBatchItemStatusConstants.Created : IntegrationBatchItemStatusConstants.Ignored,
                    Application = application,
                };
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                TenantContext.ChangeTracker.Clear();
                results[entry.Index] = FailedItem(entry.ExternalId, ex);
            }
        }
    }

    private static IntegrationApplicationBatchItemResultModel FailedItem(string externalId, Exception ex)
        => new() { ExternalId = externalId, Status = IntegrationBatchItemStatusConstants.Failed, Error = IntegrationBatchErrors.ToError(ex) };

    /// <summary>The single route's replay rule on what the batch loaded: the stored ticket when the same candidate and job are sent again, else 409
    /// <c>application_external_id_conflict</c>.</summary>
    private static TenantDataContext.Entity.Ticket ReplayTicket(ExternalReference reference, BatchEntry entry, IReadOnlyDictionary<Guid, TenantDataContext.Entity.Ticket> tickets,
        IReadOnlyDictionary<string, TenantDataContext.Entity.Job> ownJobs, IIntegrationCandidateBatch candidateBatch)
    {
        var conflict = new ConflictException("application_external_id_conflict",
            "This application id is already used for a different candidate or job.");

        if (!tickets.TryGetValue(reference.LocalId, out var ticket))
            throw conflict;   // its ticket was deleted by staff: the id stays taken, the client is not told more

        var candidateId = candidateBatch.Reference(entry.CandidateExternalId)?.LocalId;
        Guid? jobId = entry.JobExternalId != null ? ownJobs.GetValueOrDefault(entry.JobExternalId)?.Id : entry.Item.PostingId;

        if (candidateId != ticket.CandidateId || jobId != ticket.JobId)
            throw conflict;

        return ticket;
    }

    /// <summary>Rule 1 on what the batch loaded: the client's own job (any status except Cancelled), or a HireHub posting visible right now.</summary>
    private TenantDataContext.Entity.Job ResolveJobFrom(Guid clientId, BatchEntry entry, IReadOnlyDictionary<string, TenantDataContext.Entity.Job> ownJobs,
        IReadOnlyDictionary<Guid, IntegrationJobStatusConstants> statuses, IReadOnlyDictionary<Guid, TenantDataContext.Entity.Job> postingJobs)
    {
        if (entry.JobExternalId != null)
        {
            var own = ownJobs.GetValueOrDefault(entry.JobExternalId);
            if (own == null || statuses[own.Id] == IntegrationJobStatusConstants.Cancelled)
                throw JobNotFound();
            return own;
        }

        // Applying to a HireHub posting is part of reading them: opt-in per client, like /postings.
        if (!clientContext.CanReadPostings)
        {
            throw new CodedForbiddenException("postings_not_enabled",
                "Applying to HireHub's postings is not enabled for this integration client. Ask the account's administrator to enable it.");
        }

        var posting = postingJobs.GetValueOrDefault(entry.Item.PostingId!.Value) ?? throw JobNotFound();

        if (posting.IntegrationClientId == clientId)
            throw new RequestValidationException(nameof(UpsertIntegrationApplicationModel.PostingId), "This is one of your own jobs: send jobExternalId instead of postingId.");

        // Another client's external job (owner decision 2026-09-29): candidates apply on that client's own site.
        if (posting.IntegrationClientId != null)
            throw new ConflictException("apply_on_source_site", "This job belongs to another source; candidates apply for it on that source's own site.");

        return posting;
    }

    /// <summary>Rule 2 on what the batch loaded (see <see cref="CheckAnswers"/>).</summary>
    private static void CheckAnswersFrom(TenantDataContext.Entity.Job job, UpsertIntegrationApplicationModel model, bool ownJob, IReadOnlyDictionary<Guid, List<BatchQuestion>> questionsByJob)
    {
        if (ownJob)
        {
            if (model.Answers.Count > 0)
                throw new RequestValidationException(nameof(model.Answers), "answers are only accepted for a postingId application; put the answers to your own form in supplementalAnswers.");
            return;
        }

        var questions = questionsByJob.GetValueOrDefault(job.Id) ?? [];

        var unknown = model.Answers.Keys.Where(k => questions.All(q => q.Id != k)).ToList();
        if (unknown.Count > 0)
            throw new RequestValidationException(nameof(model.Answers), $"answers holds keys that are not questions of this posting: {string.Join(", ", unknown)}.");

        foreach (var question in questions.Where(x => x.IsRequired))
        {
            if (!model.Answers.TryGetValue(question.Id, out var answer) || string.IsNullOrWhiteSpace(answer))
                throw new RequestValidationException(nameof(model.Answers), $"The question '{question.Name}' ({question.Id}) is required and was not answered.");
        }
    }

    /// <summary>The addresses the blocklist is asked about for one item (see <see cref="ResolveEmailsForBlocklist"/>), from what the batch holds now.</summary>
    private static List<string> BlocklistEmails(BatchEntry entry, IIntegrationCandidateBatch candidateBatch)
    {
        if (entry.Item.Candidate != null)
            return [entry.Item.Candidate.Email.Trim()];

        var reference = candidateBatch.Reference(entry.CandidateExternalId) ?? throw CandidateNotFound();
        var current = candidateBatch.CandidateById(reference.LocalId)?.Email;

        return new[] { reference.ClientProfile?.Email, current }
            .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private sealed record BatchEntry(int Index, string ExternalId, BatchIntegrationApplicationItemModel Item, string CandidateExternalId, string? JobExternalId);

    private sealed record BatchQuestion(Guid Id, string Name, bool IsRequired);

    private sealed record LiveTicket(Guid Id, Guid? IntegrationClientId);

    private sealed record PendingApplication(BatchEntry Entry, TenantDataContext.Entity.Ticket Ticket, Guid JobId, Guid CandidateId, string? Email, string? Phone, Guid FirstStageId, DateTime OccurredAt);

    public async Task<IntegrationApplicationModel> Get(string externalId)
    {
        var clientId = RequireClientId();
        IntegrationExternalId.EnsureValid(externalId);

        var ticket = await FindOwnedTicket(clientId, externalId, tracking: false) ?? throw NotFound();
        return await BuildOne(clientId, ticket);
    }

    public async Task<IntegrationFeedModel<IntegrationApplicationModel>> List(ListIntegrationApplicationsModel query)
    {
        var clientId = RequireClientId();
        query.Validate();

        // Owned by the client on the ticket itself AND holding the client's own application reference.
        var tickets = TenantContext.Ticket.AsNoTracking().Where(x => x.IntegrationClientId == clientId
            && TenantContext.ExternalReference.Any(r => r.IntegrationClientId == clientId
                && r.EntityType == ExternalEntityTypeConstants.Application && r.LocalId == x.Id));

        var since = query.UpdatedSinceUtc;
        if (since.HasValue)
            tickets = tickets.Where(x => x.ModifiedTimestamp >= since.Value);

        if (query.Status.HasValue)
            tickets = tickets.Where(IntegrationApplicationStatusMapper.Matches(query.Status.Value));

        var total = await tickets.CountAsync();
        var page = await tickets
            .OrderBy(x => x.ModifiedTimestamp).ThenBy(x => x.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .ToListAsync();

        var items = await viewBuilder.Build(clientId, page);

        return new IntegrationFeedModel<IntegrationApplicationModel>
        {
            Items = items,
            Page = query.Page,
            PageSize = query.PageSize,
            TotalItems = total,
            HasMore = (long)query.Page * query.PageSize < total,
            NextUpdatedSince = items.Count > 0 ? items.Max(x => x.UpdatedAt) : since,
        };
    }

    public async Task<IntegrationApplicationModel> Withdraw(string externalId, WithdrawIntegrationApplicationModel model)
        => (await WithdrawCore(externalId, model)).Application;

    public async Task<IntegrationApplicationBatchResultModel> WithdrawBatch(IntegrationApplicationWithdrawBatchModel model)
    {
        RequireClientId();
        model.ValidateEnvelope();

        // Each item goes through the single withdraw as if it had been its own request: a withdrawal is one stage move through the ticket service
        // (its transition rules, history and notifications), so there is nothing to set-base. Items are independent and applied in order.
        var results = new List<IntegrationApplicationBatchItemResultModel>(model.Items.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in model.Items)
        {
            var externalId = item.ExternalId?.Trim() ?? string.Empty;
            try
            {
                IntegrationExternalId.EnsureValid(externalId);
                if (!seen.Add(externalId))
                    throw new CodedUnprocessableException("duplicate_in_batch", $"The external id '{externalId}' appears more than once in this batch; only its first item was applied.");

                var (application, moved) = await WithdrawCore(externalId, item);
                results.Add(new IntegrationApplicationBatchItemResultModel
                {
                    ExternalId = externalId,
                    Status = moved ? IntegrationBatchItemStatusConstants.Updated : IntegrationBatchItemStatusConstants.Ignored,
                    Application = application,
                });
            }
            catch (Exception ex) when (IntegrationBatchErrors.IsItemFailure(ex))
            {
                TenantContext.ChangeTracker.Clear();
                results.Add(FailedItem(externalId, ex));
            }
        }

        return new IntegrationApplicationBatchResultModel
        {
            Items = results,
            Succeeded = results.Count(x => x.Status != IntegrationBatchItemStatusConstants.Failed),
            Failed = results.Count(x => x.Status == IntegrationBatchItemStatusConstants.Failed),
        };
    }

    /// <summary>The withdraw itself; <c>Moved</c> is false when the application was already over and nothing was written.</summary>
    private async Task<(IntegrationApplicationModel Application, bool Moved)> WithdrawCore(string externalId, WithdrawIntegrationApplicationModel model)
    {
        var clientId = RequireClientId();
        IntegrationExternalId.EnsureValid(externalId);
        model.Validate();

        var ticket = await FindOwnedTicket(clientId, externalId, tracking: false) ?? throw NotFound();

        var currentKind = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.Id == ticket.CurrentStageId)
            .Select(x => x.Kind)
            .FirstAsync();

        // Already over (hired, rejected or withdrawn): nothing to do, and nothing is written.
        if (currentKind is StageKindConstants.Hired or StageKindConstants.Rejected or StageKindConstants.Withdrawn)
            return (await BuildOne(clientId, ticket), false);

        var pipelineId = await TenantContext.Job.AsNoTracking().Where(x => x.Id == ticket.JobId).Select(x => x.PipelineId).FirstAsync();
        var target = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.PipelineId == pipelineId && x.Kind == StageKindConstants.Withdrawn)
            .OrderBy(x => x.Ordinal)
            .FirstOrDefaultAsync()
            ?? throw new CodedUnprocessableException("no_withdrawn_stage",
                "The job's pipeline has no Withdrawn stage, so the application cannot be withdrawn. Ask the account's administrator to add one.");

        // MoveStage allows a reason on a Withdrawn move but does not require one: the tenant's first Withdrawn-kind reason, if any.
        var reasonId = await TenantContext.OutcomeReason.AsNoTracking()
            .Where(x => x.StageKind == StageKindConstants.Withdrawn)
            .OrderBy(x => x.CreatedTimestamp).ThenBy(x => x.Name).ThenBy(x => x.Id)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync();

        try
        {
            // IsAutomationOriginated: the move is recorded for the system actor (no staff member) and MoveStage does not fire
            // TicketEnteredStage: no automation runs for integration traffic. The pipeline's workflow and transition rules still apply.
            await ticketService.MoveStage(ticket.Id, new MoveTicketStageModel
            {
                StageId = target.Id,
                Note = model.Reason.TrimToNull(),
                OutcomeReasonId = reasonId,
                IsAutomationOriginated = true,
            });
        }
        catch (Exception ex) when (ex is InvalidOperationException or ConflictException
            || ex is CodedUnprocessableException { Code: "transition_rule_failed" })
        {
            // A transition rule, the pipeline's workflow (no Withdraw transition from the ticket's stage) or another MoveStage gate
            // refused. Its text is recruiter-internal, so the client gets a generic one.
            _logger.LogWarning(ex, "Withdraw of application {ExternalId} (ticket {TicketId}) was refused by a pipeline rule.", externalId, ticket.Id);
            throw new CodedUnprocessableException("withdraw_blocked",
                "A rule in the job's pipeline prevents this application from being withdrawn automatically. Ask the recruiter to withdraw it in HireHub.");
        }
        catch (EntityNotFoundException)
        {
            // MoveStage re-reads the ticket for its result and answers 404 for a job that has since become confidential (the
            // machine caller may not see it). If the move itself is committed that is all this call needs.
            if (!await MovedTo(ticket.Id, target.Id))
                throw;
        }

        var movedTicket = await FindOwnedTicket(clientId, externalId, tracking: false) ?? throw NotFound();
        return (await BuildOne(clientId, movedTicket), true);
    }

    // ---------- replay ----------

    private async Task<IntegrationApplicationModel> Replay(Guid clientId, ExternalReference reference, string candidateExternalId, string? jobExternalId, Guid? postingId)
    {
        var conflict = new ConflictException("application_external_id_conflict",
            "This application id is already used for a different candidate or job.");

        var ticket = await TenantContext.Ticket.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == reference.LocalId && x.IntegrationClientId == clientId);
        if (ticket == null)
            throw conflict;   // its ticket was deleted by staff: the id stays taken, the client is not told more

        var candidateId = (await FindCandidateReference(clientId, candidateExternalId))?.LocalId;
        var jobId = jobExternalId != null
            ? await TenantContext.Job.AsNoTracking().Where(x => x.IntegrationClientId == clientId && x.ExternalId == jobExternalId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync()
            : postingId;

        if (candidateId != ticket.CandidateId || jobId != ticket.JobId)
            throw conflict;

        return await BuildOne(clientId, ticket);
    }

    // ---------- rules ----------

    /// <summary>Rule 1: the client's own job (any status except Cancelled), or a HireHub posting visible right now.</summary>
    private async Task<TenantDataContext.Entity.Job> ResolveJob(Guid clientId, string? jobExternalId, Guid? postingId)
    {
        if (jobExternalId != null)
        {
            var own = await TenantContext.Job.AsNoTracking()
                .FirstOrDefaultAsync(x => x.IntegrationClientId == clientId && x.ExternalId == jobExternalId);
            if (own == null || await IntegrationJobStatusResolver.Load(TenantContext, own.Id) == IntegrationJobStatusConstants.Cancelled)
                throw JobNotFound();
            return own;
        }

        // Applying to a HireHub posting is part of reading them: opt-in per client, like /postings.
        if (!clientContext.CanReadPostings)
        {
            throw new CodedForbiddenException("postings_not_enabled",
                "Applying to HireHub's postings is not enabled for this integration client. Ask the account's administrator to enable it.");
        }

        var posting = await TenantContext.Job.AsNoTracking().Where(PublicJobVisibility.IsVisible).FirstOrDefaultAsync(x => x.Id == postingId!.Value)
            ?? throw JobNotFound();

        if (posting.IntegrationClientId == clientId)
            throw new RequestValidationException(nameof(UpsertIntegrationApplicationModel.PostingId), "This is one of your own jobs: send jobExternalId instead of postingId.");

        // Another client's external job (owner decision 2026-09-29): candidates apply on that client's own site.
        if (posting.IntegrationClientId != null)
            throw new ConflictException("apply_on_source_site", "This job belongs to another source; candidates apply for it on that source's own site.");

        return posting;
    }

    /// <summary>Rule 2. A posting's answers must be its (non-confidential) questions, and its required questions must be answered;
    /// a job the client owns takes none (the client's own form goes in <c>supplementalAnswers</c>).</summary>
    private async Task CheckAnswers(TenantDataContext.Entity.Job job, UpsertIntegrationApplicationModel model, bool ownJob)
    {
        if (ownJob)
        {
            if (model.Answers.Count > 0)
                throw new RequestValidationException(nameof(model.Answers), "answers are only accepted for a postingId application; put the answers to your own form in supplementalAnswers.");
            return;
        }

        var questions = await TenantContext.JobCustomField.AsNoTracking()
            .Where(x => x.JobId == job.Id && !x.CustomField!.IsConfidential)
            .Select(x => new { Id = x.CustomFieldId, x.CustomField!.Name, IsRequired = x.IsRequiredOverride ?? x.CustomField!.IsRequired })
            .ToListAsync();

        var unknown = model.Answers.Keys.Where(k => questions.All(q => q.Id != k)).ToList();
        if (unknown.Count > 0)
            throw new RequestValidationException(nameof(model.Answers), $"answers holds keys that are not questions of this posting: {string.Join(", ", unknown)}.");

        foreach (var question in questions.Where(x => x.IsRequired))
        {
            if (!model.Answers.TryGetValue(question.Id, out var answer) || string.IsNullOrWhiteSpace(answer))
                throw new RequestValidationException(nameof(model.Answers), $"The question '{question.Name}' ({question.Id}) is required and was not answered.");
        }
    }

    /// <summary>The email addresses the blocklist is asked about: the inline candidate's, or, for an existing candidate, both what
    /// the client sent for it and what the shared row holds now.</summary>
    private async Task<List<string>> ResolveEmailsForBlocklist(Guid clientId, UpsertIntegrationApplicationModel model)
    {
        if (model.Candidate != null)
            return [model.Candidate.Email.Trim()];

        var reference = await FindCandidateReference(clientId, model.CandidateExternalId!.Trim()) ?? throw CandidateNotFound();
        var current = await TenantContext.Candidate.AsNoTracking().Where(x => x.Id == reference.LocalId).Select(x => x.Email).FirstOrDefaultAsync();

        return new[] { reference.ClientProfile?.Email, current }
            .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ---------- helpers ----------

    private Guid RequireClientId()
        => clientContext.HasClient
            ? clientContext.ClientId!.Value
            : throw new InvalidOperationException("No integration client is bound to this request.");

    private string SourceLabel()
        => string.IsNullOrWhiteSpace(clientContext.SourceLabel) ? clientContext.Name ?? "Integration" : clientContext.SourceLabel;

    /// <summary>"{SourceLabel}" or "{SourceLabel} / {source}". A result over the column's 100 characters is refused rather than cut.</summary>
    private string BuildSource(string? subSource)
    {
        var sub = subSource.TrimToNull();
        var value = sub == null ? SourceLabel() : $"{SourceLabel()} / {sub}";
        if (value.Length > TenantDataContext.Entity.Ticket.MaxLengthValues.Source)
            throw new RequestValidationException(nameof(UpsertIntegrationApplicationModel.Source), $"source is too long: with the client's source label it must be {TenantDataContext.Entity.Ticket.MaxLengthValues.Source} characters or fewer.");
        return value;
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private static CodedNotFoundException NotFound()
        => new("application_not_found", "No application with this external id exists for this client.");

    private static CodedNotFoundException JobNotFound()
        => new("job_not_found", "No job is available to apply to with this id.");

    private static CodedNotFoundException CandidateNotFound()
        => new("candidate_not_found", "No candidate with this external id exists for this client. Send the candidate first, or inline in the application.");

    private Task<ExternalReference?> FindReference(Guid clientId, string externalId)
        => TenantContext.ExternalReference.AsNoTracking()
            .FirstOrDefaultAsync(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.Application && x.ExternalId == externalId);

    private Task<ExternalReference?> FindCandidateReference(Guid clientId, string externalId)
        => TenantContext.ExternalReference.AsNoTracking()
            .FirstOrDefaultAsync(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.Candidate && x.ExternalId == externalId);

    /// <summary>The client's ticket for its own application id (through the reference AND the ticket's own client), or null.</summary>
    private async Task<TenantDataContext.Entity.Ticket?> FindOwnedTicket(Guid clientId, string externalId, bool tracking)
    {
        var reference = await FindReference(clientId, externalId);
        if (reference == null)
            return null;

        var tickets = tracking ? TenantContext.Ticket.AsQueryable() : TenantContext.Ticket.AsNoTracking();
        return await tickets.FirstOrDefaultAsync(x => x.Id == reference.LocalId && x.IntegrationClientId == clientId);
    }

    private async Task<IntegrationApplicationModel> BuildOne(Guid clientId, TenantDataContext.Entity.Ticket ticket)
        => (await viewBuilder.Build(clientId, [ticket])).SingleOrDefault() ?? throw NotFound();

    private async Task<bool> MovedTo(Guid ticketId, Guid stageId)
        => await TenantContext.Ticket.AsNoTracking().AnyAsync(x => x.Id == ticketId && x.CurrentStageId == stageId);
}
