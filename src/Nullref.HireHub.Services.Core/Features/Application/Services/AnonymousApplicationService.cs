using Nullref.HireHub.Services.Core.Features.Application.Models;
using Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Chat.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Features.Referral.Services;
using Nullref.HireHub.Services.Core.Features.PublicCareerSite.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Features.Application.Services;

public interface IAnonymousApplicationService
{
    /// <summary>The public form's question shape for this Job — ordered JobCustomFields joined
    /// to their CustomField name/type/effective-required flag. Only a currently publicly visible
    /// Job (PublicJobVisibility.IsVisible, the same rule PublicCareerSiteService uses) returns
    /// anything; an invisible or nonexistent job 404-shapes the same way GetJob already
    /// does.</summary>
    [QueryMethod]
    Task<ListItemsModel<JobQuestionModel>> GetQuestions(Guid jobId);

    /// <summary>The one genuinely complex method this chunk adds (TIER0-CHUNK7-SPEC.md §7):
    /// de-duplicates by email, enforces one live Ticket per (Candidate, Job) on this public path
    /// only, and writes the Candidate (if new) + Ticket + its initial TicketStageTransition in a
    /// single SaveChangesAsync. A brand-new Candidate also gets Candidate.Source = "Career Site"
    /// via ICandidateService.SetSource, in its own secondary, non-transactional save.</summary>
    [CommandMethod]
    Task<TicketModel> Submit(Guid jobId, SubmitApplicationModel model);

    /// <summary>Writes a capped batch of per-question drop-off telemetry events
    /// (TIER0-CHUNK7-SPEC.md §0 Decision 9). No audit logging — this is anonymous telemetry, not
    /// an action on tenant business data.</summary>
    [CommandMethod]
    Task RecordFunnelEvents(Guid jobId, RecordFunnelEventsAnonymousApplicationModel model);
}

/// <summary>
/// The anonymous public-application surface (TIER0-CHUNK7-SPEC.md) — the first anonymous WRITE
/// anywhere in this codebase. Plain ServiceBase, ambient TenantContext access, no exceptions
/// (Decision 3): PublicTenantResolutionMiddleware already resolves TenantId for any route under
/// /api/v1/public/{tenantSlug} before this service is ever constructed, exactly like
/// PublicCareerSiteService (Chunk 6, post-correction) — there is no explicit tenantId parameter
/// on any method here.
///
/// TIER0-CHUNK7-SPEC.md §2 flagged AuditableEntityBase's CreatedBy/ModifiedBy stamping under an
/// unset IUserContextService.UserId as this chunk's single biggest open risk, since every prior
/// write in this codebase came from an authenticated staff member. A throwaway InMemory-provider
/// test (run before any of this class was written, per the spec's own instruction) confirmed
/// SaveChangesAsync does NOT throw with UserId left at Guid.Empty — CreatedBy/ModifiedBy simply
/// stamp as an empty string. See this project's AGENTS.md and TenantDataContext/AGENTS.md for the
/// confirmed result.
/// </summary>
[ScopedLifetime]
public class AnonymousApplicationService(
    IServiceConfiguration serviceConfiguration,
    IAuditService auditService,
    IApplicationIntegrityService applicationIntegrityService,
    IIdentityVerificationService identityVerificationService,
    ICandidateService candidateService,
    IChatNotifier? chatNotifier,
    INotificationEvents? notificationEvents,
    IReferralTrackingService? referralTracking)
    : ServiceBase(serviceConfiguration), IAnonymousApplicationService
{
    /// <summary>Chat and mobile notifications but no referral tracking (tests): a referral code on the application is ignored.</summary>
    public AnonymousApplicationService(
        IServiceConfiguration serviceConfiguration,
        IAuditService auditService,
        IApplicationIntegrityService applicationIntegrityService,
        IIdentityVerificationService identityVerificationService,
        ICandidateService candidateService,
        IChatNotifier? chatNotifier,
        INotificationEvents? notificationEvents)
        : this(serviceConfiguration, auditService, applicationIntegrityService, identityVerificationService, candidateService, chatNotifier, notificationEvents, null)
    {
    }

    /// <summary>Chat notifier but no mobile notifications (tests): nothing is written to the notification inbox.</summary>
    public AnonymousApplicationService(
        IServiceConfiguration serviceConfiguration,
        IAuditService auditService,
        IApplicationIntegrityService applicationIntegrityService,
        IIdentityVerificationService identityVerificationService,
        ICandidateService candidateService,
        IChatNotifier? chatNotifier)
        : this(serviceConfiguration, auditService, applicationIntegrityService, identityVerificationService, candidateService, chatNotifier, null)
    {
    }

    /// <summary>Without chat or mobile notifications (tests, the MockData seeder): nothing is ever posted to Slack / Teams or written to the inbox. DI uses the
    /// constructor with both notifiers.</summary>
    public AnonymousApplicationService(
        IServiceConfiguration serviceConfiguration,
        IAuditService auditService,
        IApplicationIntegrityService applicationIntegrityService,
        IIdentityVerificationService identityVerificationService,
        ICandidateService candidateService)
        : this(serviceConfiguration, auditService, applicationIntegrityService, identityVerificationService, candidateService, null, null)
    {
    }

    /// <summary>Matches JobQuestionService.MaxQuestionsPerJob (Decision 2) — a batch can never
    /// need to describe more question-level events than a job could possibly have questions,
    /// plus the flow-level ones, but 25 is the stated cap either way (TIER0-CHUNK7-SPEC.md
    /// §5).</summary>
    public const int MaxFunnelEventBatchSize = 25;

    /// <summary>The <c>Ticket.Source</c> (and, for a new applicant, <c>Candidate.Source</c>) of a career-site application.</summary>
    public const string CareerSiteSource = "Career Site";

    /// <summary>Chunk 49c: the <c>Ticket.Source</c> / <c>Candidate.Source</c> of an application that came through a printed
    /// job flyer's QR code (the career-site link carries <c>?src=flyer</c>, which the apply page sends as
    /// <see cref="SubmitApplicationModel.Source"/> = <see cref="FlyerSourceToken"/>).</summary>
    public const string FlyerSource = "Flyer / QR";

    /// <summary>The only <see cref="SubmitApplicationModel.Source"/> value the public apply accepts.</summary>
    public const string FlyerSourceToken = "flyer";

    /// <summary>Maps the anonymous caller's self-reported channel onto a fixed label. Anything but the known token (null,
    /// blank, unknown, other casing of a different word) is ignored and falls back to <see cref="CareerSiteSource"/>: the
    /// endpoint is public, so a caller can never write a free-text source into the report.</summary>
    private static string ResolveSource(string? requested) =>
        string.Equals(requested?.Trim(), FlyerSourceToken, StringComparison.OrdinalIgnoreCase) ? FlyerSource : CareerSiteSource;

    public async Task<ListItemsModel<JobQuestionModel>> GetQuestions(Guid jobId)
    {
        var job = await TenantContext.Job.AsNoTracking()
            .Where(PublicJobVisibility.IsVisible)
            .FirstOrDefaultAsync(x => x.Id == jobId)
            .ThrowIfNotFoundAsync(nameof(GetQuestions));

        return new ListItemsModel<JobQuestionModel>
        {
            Items = await JobQuestionService.Project(TenantContext.JobCustomField.AsNoTracking().Where(x => x.JobId == jobId))
            .OrderBy(x => x.DisplayOrder)
            .ToListAsync()
        };
    }

    public async Task<TicketModel> Submit(Guid jobId, SubmitApplicationModel model)
    {
        model.Validate();

        // Chunk 46c (owner decision 2026-09-29): a job an integration client owns and posted to the career site is
        // applied for on the client's own site (Job.ExternalUrl), never here. Refused before any work is done, and
        // only for a PUBLICLY VISIBLE job: an invisible job still 404s below, so this cannot reveal a hidden job.
        if (await TenantContext.Job.AsNoTracking().Where(PublicJobVisibility.IsVisible)
                .AnyAsync(x => x.Id == jobId && x.ExternalUrl != null))
        {
            throw new ConflictException("apply_on_source_site",
                $"{nameof(Submit)}: job {jobId} is applied for on the source site, not through HireHub.");
        }

        // Required-question enforcement (Decision 6) — this only reads JobCustomField/
        // CustomField rows, independent of the Job's own posted/open/confidential flags, so it
        // can run before the visibility re-check below (same order TIER0-CHUNK7-SPEC.md §7
        // lists them in). This needs data beyond the model itself, so it can't be a pure
        // IValidatableObject check on SubmitApplicationModel alone — the same two-step shape
        // TicketService.List's SavedViewId resolution already uses for a check that needs data
        // beyond the model itself.
        var questions = await JobQuestionService.Project(TenantContext.JobCustomField.AsNoTracking().Where(x => x.JobId == jobId)).ToListAsync();
        foreach (var question in questions.Where(x => x.IsRequired))
        {
            if (!model.Answers.TryGetValue(question.CustomFieldId, out var answer) || string.IsNullOrEmpty(answer))
            {
                throw new ArgumentException(
                    $"{nameof(Submit)}: question '{question.Name}' ({question.CustomFieldId}) is required and was not answered.");
            }
        }

        // Blocklist hard-block (TIER0-CHUNK22-SPEC.md §0 Decisions 8/9/11) — checked before any
        // Candidate/Ticket row is created or touched, and before the job-visibility re-check
        // below (§8 step 1's exact placement). ipAddress is resolved once here and reused by
        // EvaluateHeuristics further down. Every real request has one (Decision 2); "unknown" is
        // only a defensive fallback for the nullable field itself.
        var ipAddress = UserContextService.IpAddress ?? "unknown";
        if (await applicationIntegrityService.IsBlocklisted(model.Email, ipAddress))
        {
            await auditService.Log(AuditSubjectTypeConstants.ApplicationIntegrityBlock, Guid.Empty, AuditActionConstants.Create,
                DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting, AuditResultConstants.Denied);

            throw new ApplicationBlockedException(
                $"{nameof(Submit)}: submission for job {jobId} matched the spam blocklist.");
        }

        // A job posted when the candidate loaded the form but closed/unposted/made-confidential
        // before they clicked submit must not silently accept an application — reject with the
        // same not-found shape GetQuestions/GetJob already use for an invisible job, never a
        // distinguishable "closed since you started" message that would confirm the job existed
        // and changed state.
        var job = await TenantContext.Job.AsNoTracking()
            .Where(PublicJobVisibility.IsVisible)
            .FirstOrDefaultAsync(x => x.Id == jobId)
            .ThrowIfNotFoundAsync(nameof(Submit));

        // Candidate de-duplication by email (Decision 4). A null Email always creates a new
        // Candidate — there is nothing to match on.
        TenantDataContext.Entity.Candidate? candidate = null;
        if (!string.IsNullOrEmpty(model.Email))
        {
            var normalizedEmail = model.Email.ToLowerInvariant();
            candidate = await TenantContext.Candidate
                .FirstOrDefaultAsync(x => x.Email != null && x.Email.ToLower() == normalizedEmail);
        }

        var isNewCandidate = candidate == null;

        if (candidate != null)
        {
            // One live Ticket per (Candidate, Job) on this public path only — TicketService.Create
            // (the internal, staff-facing path) is untouched and keeps allowing a knowing re-open.
            // "Live" = current stage's Kind is Active or OnHold; Hired/Rejected/Withdrawn are
            // terminal, so a second application after one of those is allowed (a rejected
            // candidate reapplying, e.g. a year later).
            var hasLiveTicket = await TenantContext.Ticket.AsNoTracking()
                .Where(x => x.CandidateId == candidate.Id && x.JobId == jobId)
                .Select(x => x.CurrentStage!.Kind)
                .AnyAsync(kind => kind == StageKindConstants.Active || kind == StageKindConstants.OnHold);

            if (hasLiveTicket)
            {
                // TIER0-CHUNK22-SPEC.md §0 Decision 3/11: the underlying Tier-1 rule is
                // unchanged from TIER0-CHUNK7-SPEC.md §0 Decision 4 — only its transport
                // changes, from a bare InvalidOperationException (an unhandled 500, since no
                // exception-handling middleware exists anywhere in this solution) to a typed
                // exception PublicApplicationController.Apply now maps to a real 409.
                await auditService.Log(AuditSubjectTypeConstants.ApplicationIntegrityBlock, Guid.Empty, AuditActionConstants.Create,
                    DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting, AuditResultConstants.Denied);

                throw new DuplicateApplicationException(
                    $"{nameof(Submit)}: this candidate already has a live application for job {jobId}.");
            }
        }
        else
        {
            candidate = new TenantDataContext.Entity.Candidate
            {
                FirstName = model.FirstName,
                LastName = model.LastName,
                Email = model.Email,
                Phone = model.Phone,
                ResumeUrl = model.ResumeStorageKey,
                ResumeFileName = model.ResumeFileName,
            };
            TenantContext.Candidate.Add(candidate);
        }

        // Ticket creation, done by hand rather than via ITicketService.Create — that method's
        // CreateTicketModel has no way to express "and also possibly create the Candidate
        // atomically in the same transaction," and splitting this into two separate
        // SaveChangesAsync calls would reintroduce exactly the two-phase-write risk
        // JobService.MoveStage's Chunk 4 note already warns against.
        var firstStage = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => x.PipelineId == job.PipelineId)
            .OrderBy(x => x.Ordinal)
            .FirstOrDefaultAsync()
            ?? throw new InvalidOperationException(
                $"{nameof(Submit)}: pipeline {job.PipelineId} has no stages; job {jobId} cannot accept candidates.");

        var occurredAt = DateTime.UtcNow;
        // Phase 3: a good referral code makes the source "Referral" (the checks live in the tracking service; a bad code is just ignored).
        var referral = referralTracking == null ? null : await referralTracking.Match(model.ReferralCode, jobId, model.Email);
        var source = referral != null ? ReferralTrackingService.ReferralSource : ResolveSource(model.Source);

        var ticket = new TenantDataContext.Entity.Ticket
        {
            Title = $"{model.FirstName} {model.LastName}",
            CandidateId = candidate.Id,
            JobId = jobId,
            CurrentStageId = firstStage.Id,
            CurrentStageEnteredAt = occurredAt,
            // TIER0-CHUNK13-SPEC.md §0 Decision 4: every Ticket needs a PortalToken, not
            // only ones created through TicketService.Create — this is the pipeline's other
            // Ticket-creation call site (a candidate applying directly, with no staff member
            // involved).
            PortalToken = OpaqueTokenGenerator.Generate(),
            // Chunk 46e (INTEGRATION-API-SPEC.md 5.5): the ticket now records where it came from. Same literal the
            // Candidate.Source below uses for a first-time applicant.
            Source = source,
            CustomFieldValues = model.Answers.Count == 0
                ? []
                : model.Answers.ToDictionary(x => x.Key, x => string.IsNullOrEmpty(x.Value) ? null : x.Value),
        };
        TenantContext.Ticket.Add(ticket);

        // Decision 5: a system-created Ticket's initial TicketStageTransition has
        // ActorUserId = null, IsAutomated = true — no staff member did this. Reuses the field
        // exactly as its own doc comment already documents ("Null only for system-initiated
        // moves"), not a new column or enum.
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

        // Tier-2 soft-flag heuristics (TIER0-CHUNK22-SPEC.md §0 Decisions 4/5/14) — never blocks,
        // only ever sets an informational marker on the in-memory Ticket before it's saved (no
        // second save). model.OptOutOfIntegrityChecks suppresses only this heuristic computation
        // — never the blocklist hard block above or the Tier-1 duplicate rule, both of which
        // already ran (or, for a brand-new candidate, don't apply) before this point.
        if (!model.OptOutOfIntegrityChecks)
        {
            var flagReason = await applicationIntegrityService.EvaluateHeuristics(candidate.Id, jobId, model.Email, model.Phone, ipAddress);
            if (flagReason != null)
            {
                ticket.IntegrityFlagged = true;
                ticket.IntegrityFlagReason = flagReason;
            }
        }

        // Both the Candidate (if new) and the Ticket + its TicketStageTransition are added to the
        // same TenantContext and saved here, in one SaveChangesAsync — this must never become two
        // separate saves (TIER0-CHUNK7-SPEC.md §7 step 4).
        await TenantContext.SaveChangesAsync();

        // Confirmed harmless by this chunk's own throwaway risk test (see this class's doc
        // comment) — UserContextService.UserId is Guid.Empty here (no authenticated caller at
        // all), and IAuditService.Log already treats that as an anonymous actor
        // (ActorUserId = null), the same handling AuditServiceTests' "actor/anonymous handling"
        // case already covers from Chunk 3.
        if (isNewCandidate)
        {
            // Career-site applicants never went through CandidateService.Create, so nothing else
            // ever set Candidate.Source/wrote a CandidateSourceHistory row for this candidate —
            // unlike every other candidate-creation path (CandidateService.Create takes Source
            // from the caller; CSV import defaults to "CSV Import"; the referral path hardcodes
            // "Referral"). "Career Site" follows that same plain-string-literal precedent (there
            // is no Source enum). Deliberately a second, independent SaveChangesAsync (via
            // SetSource → CandidateService's private WriteSourceHistory helper) — the same
            // non-transactional secondary-write pattern this method already uses below for
            // identity verification; nothing depends on this being atomic with the primary
            // Candidate+Ticket save, and this reuses the already-tested WriteSourceHistory logic
            // rather than duplicating candidate-source-history bookkeeping inline. Only for a
            // brand-new candidate — an existing candidate re-applying keeps whatever Source was
            // set at their original creation (matches existing precedent: Source is only ever
            // set at candidate-creation time, never silently overwritten by a later
            // application).
            await candidateService.SetSource(candidate.Id, new SetCandidateSourceModel { Source = source });

            await auditService.Log(AuditSubjectTypeConstants.Candidate, candidate.Id, AuditActionConstants.Create,
                DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        }

        await auditService.Log(AuditSubjectTypeConstants.Ticket, ticket.Id, AuditActionConstants.Create,
            DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

        // Identity verification (TIER0-CHUNK22-SPEC.md §0 Decisions 16/17) — only for a
        // brand-new Candidate, only when the tenant opted in. Deliberately a separate, small,
        // non-transactional SaveChangesAsync: nothing else depends on this being atomic with the
        // Candidate+Ticket write above (Decision 17), and a NoopIdentityVerificationService call
        // can never itself fail in a way that should roll back an already-committed application.
        if (isNewCandidate)
        {
            var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
            if (company != null && company.IdentityVerificationEnabled)
            {
                candidate.IdentityVerificationStatus = await identityVerificationService.RequestVerification(candidate.Id);
                await TenantContext.SaveChangesAsync();
            }
        }

        if (referral != null && referralTracking != null)
            await referralTracking.Attach(referral, ticket.Id);

        // Chunk 50b: tell the chat channels (queue only, never throws, never waits for the network).
        if (chatNotifier != null)
            await chatNotifier.Notify(new ChatEvent(ChatEventKindConstants.NewApplication, ticket.Id));

        // Mobile inbox: the job's owners hear about the new applicant (never throws).
        if (notificationEvents != null)
            await notificationEvents.TicketCreated(ticket.Id);

        return ToTicketModel(ticket);
    }

    public async Task RecordFunnelEvents(Guid jobId, RecordFunnelEventsAnonymousApplicationModel model)
    {
        var events = model.Events;

        if (events.Count == 0)
            return;

        if (events.Count > MaxFunnelEventBatchSize)
        {
            throw new ArgumentException(
                $"{nameof(RecordFunnelEvents)}: a batch of {events.Count} events exceeds the {MaxFunnelEventBatchSize}-event cap.");
        }

        // Server time, not client-supplied — a misconfigured client clock can't corrupt the
        // funnel timeline.
        var occurredAt = DateTime.UtcNow;

        foreach (var funnelEvent in events)
        {
            TenantContext.ApplicationFunnelEvent.Add(new TenantDataContext.Entity.ApplicationFunnelEvent
            {
                JobId = jobId,
                SessionId = funnelEvent.SessionId,
                CustomFieldId = funnelEvent.CustomFieldId,
                EventType = funnelEvent.EventType,
                OccurredAt = occurredAt,
            });
        }

        // No IAuditService.Log call — this is anonymous telemetry, not an action on tenant
        // business data the way Candidate/Ticket creation is; IAuditService's existing scope
        // (TIER0-CHUNK3-SPEC.md §0) was never meant to cover it.
        await TenantContext.SaveChangesAsync();
    }

    private static TicketModel ToTicketModel(TenantDataContext.Entity.Ticket entity) => new()
    {
        Id = entity.Id,
        Title = entity.Title,
        CandidateId = entity.CandidateId,
        JobId = entity.JobId,
        CurrentStageId = entity.CurrentStageId,
        CurrentStageEnteredAt = entity.CurrentStageEnteredAt,
        AssignedToUserId = entity.AssignedToUserId,
        CustomFieldValues = entity.CustomFieldValues,
        IntegrityFlagged = entity.IntegrityFlagged,
        IntegrityFlagReason = entity.IntegrityFlagReason,
        Source = entity.Source,
    };
}
