using Microsoft.Extensions.Logging;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Chat.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Utilities;
using Nullref.HireHub.Services.Core.Features.StaffAction.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Offer.Services;

public interface IOfferService
{
    [QueryMethod]
    Task<ListItemsModel<OfferModel>> List(Guid ticketId);
    /// <summary>The tenant-wide offer-approvals queue (GET /tickets/pending-approval-offers,
    /// staff-facing follow-up, 2026-09-25) -- every Offer currently PendingApproval across every
    /// ticket the caller may see, enriched with candidate/job context. Mirrors
    /// ITicketService.GetGhostedTickets's shape/purpose for a different worklist.</summary>
    [QueryMethod]
    Task<ListItemsModel<PendingApprovalOfferModel>> ListPendingApproval();
    [QueryMethod]
    Task<OfferModel> Get(Guid ticketId, GetOfferModel model);
    [CommandMethod]
    Task<OfferModel> Create(Guid ticketId, SaveOfferModel model);
    [CommandMethod]
    Task<OfferModel> Update(Guid ticketId, UpdateOfferModel model);
    [CommandMethod]
    Task<OfferModel> SubmitForApproval(Guid ticketId, SubmitForApprovalOfferModel model);
    [CommandMethod]
    Task<OfferModel> Approve(Guid ticketId, ApproveOfferModel model);
    [CommandMethod]
    Task<OfferModel> Reject(Guid ticketId, RejectOfferModel model);
    [CommandMethod]
    Task<OfferModel> Extend(Guid ticketId, ExtendOfferModel model);
    [CommandMethod]
    Task<OfferModel> Rescind(Guid ticketId, RescindOfferModel model);

    // Public (token-keyed, no ticketId — the token IS the caller's only credential):
    [QueryMethod]
    Task<PublicOfferModel> GetByToken(string token);
    [CommandMethod]
    Task<PublicOfferModel> Accept(string token, AcceptOfferModel model);
    [CommandMethod]
    Task<PublicOfferModel> Decline(string token, DeclineOfferModel model);

    // Session-authorised (the mobile app's candidate): the same acceptance and decline as the token flow above, but the candidate proves ownership of the offer's
    // application by their session identity (normalized email) instead of holding the token. Both run the exact same core as the token methods; they only differ in how
    // the offer is found (id + owner, 404 when it is not the caller's) and in answering an offer that is no longer Extended with a coded 409 instead of a 404.
    // Not attributed: they are called by CandidateMobile's offer service, which resolves the identity.
    Task<PublicOfferModel> AcceptForCandidate(Guid offerId, string candidateEmail, AcceptOfferModel model);
    Task<PublicOfferModel> DeclineForCandidate(Guid offerId, string candidateEmail, DeclineOfferModel model);
}

/// <summary>
/// The Offer state machine (TIER0-CHUNK11B-SPEC.md §0 Decisions 3/4/5/7/8/9/10). Every method
/// that moves Status validates it is being called from the right starting status first
/// (RequireStatus) and rejects otherwise — the graph is: Draft -> PendingApproval -> Approved ->
/// Extended -> {Accepted | Declined}; Extended -> Rescinded; PendingApproval -> Rejected
/// (terminal, no resubmission loop).
///
/// Neither Accept nor Decline calls any email service or TicketService.MoveStage (Decision 10) —
/// a staff member sees the offer is Accepted and makes the deliberate MoveStage call themselves.
/// </summary>
[ScopedLifetime]
public class OfferService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IAuditService auditService,
    IOfferLetterRenderingService offerLetterRenderingService,
    IStaffActionNotifier? staffActionNotifier,
    IChatNotifier? chatNotifier,
    INotificationEvents? notificationEvents)
    : ServiceBase(serviceConfiguration), IOfferService
{
    /// <summary>Approval-email and chat notifiers but no mobile notifications (tests): nothing is written to the notification inbox.</summary>
    public OfferService(
        IServiceConfiguration serviceConfiguration,
        IJobAuthorizationService jobAuthorizationService,
        IAuditService auditService,
        IOfferLetterRenderingService offerLetterRenderingService,
        IStaffActionNotifier? staffActionNotifier,
        IChatNotifier? chatNotifier)
        : this(serviceConfiguration, jobAuthorizationService, auditService, offerLetterRenderingService, staffActionNotifier, chatNotifier, null)
    {
    }

    /// <summary>Without the approval-email notifier and chat notifier (tests, the MockData seeder): nothing is ever emailed or
    /// posted. DI uses the seven-argument constructor above.</summary>
    public OfferService(
        IServiceConfiguration serviceConfiguration,
        IJobAuthorizationService jobAuthorizationService,
        IAuditService auditService,
        IOfferLetterRenderingService offerLetterRenderingService)
        : this(serviceConfiguration, jobAuthorizationService, auditService, offerLetterRenderingService, null, null, null)
    {
    }

    /// <summary>Chunk 51 shape kept for callers that pass only the approval-email notifier: no chat notifications.</summary>
    public OfferService(
        IServiceConfiguration serviceConfiguration,
        IJobAuthorizationService jobAuthorizationService,
        IAuditService auditService,
        IOfferLetterRenderingService offerLetterRenderingService,
        IStaffActionNotifier? staffActionNotifier)
        : this(serviceConfiguration, jobAuthorizationService, auditService, offerLetterRenderingService, staffActionNotifier, null, null)
    {
    }

    /// <summary>"Live" per Decision 4 — a ticket may have at most one offer in any of these
    /// statuses at a time.</summary>
    private static readonly OfferStatusConstants[] LiveStatuses =
    [
        OfferStatusConstants.Draft,
        OfferStatusConstants.PendingApproval,
        OfferStatusConstants.Approved,
        OfferStatusConstants.Extended,
    ];

    public async Task<ListItemsModel<OfferModel>> List(Guid ticketId)
    {
        var (ticket, _) = await LoadVisibleTicketAndJob(ticketId);
        if (ticket == null)
            return new ListItemsModel<OfferModel> { Items = [] };

        var offers = await TenantContext.Offer.AsNoTracking()
            .Where(x => x.TicketId == ticketId)
            .OrderByDescending(x => x.CreatedTimestamp)
            .Select(x => x.ToModel())
            .ToListAsync();

        foreach (var offer in offers)
            await StripCompensationIfNeeded(offer);

        return new ListItemsModel<OfferModel> { Items = offers };
    }

    /// <summary>See IOfferService.ListPendingApproval's own doc comment. Confidentiality-aware
    /// per-row (same job-confidentiality gate LoadVisibleTicketAndJob applies to every other
    /// Offer read path in this service, applied here via the same batch
    /// HasTenantWidePermission/GetJobIdsWithActorGrant pattern JobService.List already uses,
    /// since this query spans every job at once rather than one already-resolved job) and
    /// compensation-masking-aware (same StripCompensationIfNeeded rule, applied once for the
    /// whole result set rather than per row since it depends only on the caller, not the row).
    /// </summary>
    public async Task<ListItemsModel<PendingApprovalOfferModel>> ListPendingApproval()
    {
        var userId = UserContextService.UserId;

        var rows = await TenantContext.Offer.AsNoTracking()
            .Include(x => x.Ticket)
            .Where(x => x.Status == OfferStatusConstants.PendingApproval)
            .ToListAsync();

        // A PendingApproval offer whose Ticket has since been hard-deleted (RetentionPurgeService)
        // shouldn't surface here -- defensive, not expected in practice (Decision 4 limits a
        // ticket to one live offer, and a live offer's ticket is never itself tombstoned/purged
        // while the offer is still live).
        var withTicket = rows.Where(x => x.Ticket != null).ToList();
        if (withTicket.Count == 0)
            return new ListItemsModel<PendingApprovalOfferModel> { Items = [] };

        var jobIds = withTicket.Select(x => x.Ticket!.JobId).Distinct().ToList();
        var jobs = await TenantContext.Job.AsNoTracking()
            .Where(x => jobIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x);

        // Same batch confidentiality-filter pattern JobService.List uses -- one tenant-wide
        // permission check plus (at most) one actor-grant-set fetch, not a per-row call.
        var canViewConfidential = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs);
        var grantedJobIds = canViewConfidential ? null : await jobAuthorizationService.GetJobIdsWithActorGrant(userId);

        var visible = withTicket
            .Where(x => jobs.TryGetValue(x.Ticket!.JobId, out var job)
                && (!job.IsConfidential || canViewConfidential || grantedJobIds!.Contains(job.Id)))
            .ToList();

        if (visible.Count == 0)
            return new ListItemsModel<PendingApprovalOfferModel> { Items = [] };

        var candidateIds = visible.Select(x => x.Ticket!.CandidateId).Distinct().ToList();
        var candidateNames = await TenantContext.Candidate.AsNoTracking()
            .Where(x => candidateIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => $"{x.FirstName} {x.LastName}".Trim());

        // Same StripCompensationIfNeeded rule as every other read on this service, just checked
        // once for the whole set instead of per OfferModel -- the caller doesn't change row to
        // row.
        var canViewCompensation = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewCompensation);

        return new ListItemsModel<PendingApprovalOfferModel>
        {
            Items = visible
                .OrderBy(x => x.SubmittedForApprovalAt)
                .Select(x => new PendingApprovalOfferModel
                {
                    OfferId = x.Id,
                    TicketId = x.Ticket!.Id,
                    CandidateId = x.Ticket!.CandidateId,
                    CandidateDisplayName = candidateNames.GetValueOrDefault(x.Ticket!.CandidateId, string.Empty),
                    JobId = x.Ticket!.JobId,
                    JobTitle = jobs[x.Ticket!.JobId].Title,
                    CompensationAmount = canViewCompensation ? x.CompensationAmount : null,
                    CompensationCurrency = canViewCompensation ? x.CompensationCurrency : null,
                    StartDate = x.StartDate,
                    SubmittedForApprovalAt = x.SubmittedForApprovalAt ?? default,
                }).ToList()
        };
    }

    public async Task<OfferModel> Get(Guid ticketId, GetOfferModel model)
    {
        var offerId = model.OfferId;

        var (ticket, _) = await LoadVisibleTicketAndJob(ticketId);

        TenantEntity.Offer? entity = null;
        if (ticket != null)
            entity = await TenantContext.Offer.AsNoTracking().FirstOrDefaultAsync(x => x.Id == offerId && x.TicketId == ticketId);

        entity.ThrowIfNotFound(nameof(Get));

        var resultModel = entity!.ToModel();
        await StripCompensationIfNeeded(resultModel);
        return resultModel;
    }

    public async Task<OfferModel> Create(Guid ticketId, SaveOfferModel model)
    {
        model.Validate();

        var (ticket, job) = await LoadVisibleTicketAndJob(ticketId);
        ticket.ThrowIfNotFound(nameof(Create));
        job.ThrowIfNotFound(nameof(Create));

        // Decision 4: at most one live offer per ticket. Multiple historical
        // (Rescinded/Declined/Rejected) offers are allowed.
        if (await TenantContext.Offer.AsNoTracking().AnyAsync(x => x.TicketId == ticketId && LiveStatuses.Contains(x.Status)))
            throw new InvalidOperationException($"{nameof(Create)}: Ticket {ticketId} already has a live offer.");

        var entity = new TenantEntity.Offer
        {
            TicketId = ticketId,
            Status = OfferStatusConstants.Draft,
            CompensationAmount = model.CompensationAmount,
            CompensationCurrency = model.CompensationCurrency,
            StartDate = model.StartDate,
            OfferLetterTemplateId = model.OfferLetterTemplateId,
        };

        TenantContext.Offer.Add(entity);
        await TenantContext.SaveChangesAsync();

        var resultModel = entity.ToModel();
        await StripCompensationIfNeeded(resultModel);
        return resultModel;
    }

    public async Task<OfferModel> Update(Guid ticketId, UpdateOfferModel model)
    {
        model.Validate();
        var offerId = model.OfferId;
        var offer = model.Offer;

        var entity = await LoadTrackedOffer(ticketId, offerId, nameof(Update));
        RequireStatus(entity, OfferStatusConstants.Draft, nameof(Update));

        entity.CompensationAmount = offer.CompensationAmount;
        entity.CompensationCurrency = offer.CompensationCurrency;
        entity.StartDate = offer.StartDate;
        entity.OfferLetterTemplateId = offer.OfferLetterTemplateId;

        await TenantContext.SaveChangesAsync();

        var resultModel = entity.ToModel();
        await StripCompensationIfNeeded(resultModel);
        return resultModel;
    }

    public async Task<OfferModel> SubmitForApproval(Guid ticketId, SubmitForApprovalOfferModel model)
    {
        var offerId = model.OfferId;

        var entity = await LoadTrackedOffer(ticketId, offerId, nameof(SubmitForApproval));
        RequireStatus(entity, OfferStatusConstants.Draft, nameof(SubmitForApproval));

        entity.Status = OfferStatusConstants.PendingApproval;
        entity.SubmittedForApprovalAt = DateTime.UtcNow;

        await TenantContext.SaveChangesAsync();

        // Chunk 51: tell the approvers, with a one-click link each. Best effort: an email problem never fails the submission.
        if (staffActionNotifier != null)
        {
            try
            {
                await staffActionNotifier.NotifyOfferSubmittedForApproval(entity.Id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Approval emails for offer {OfferId} could not be sent.", entity.Id);
            }
        }

        // Chunk 50b: chat channels (queue only, never throws).
        if (chatNotifier != null)
            await chatNotifier.Notify(new ChatEvent(ChatEventKindConstants.OfferAwaitingApproval, entity.TicketId));

        // Mobile inbox: the approvers (never throws).
        if (notificationEvents != null)
            await notificationEvents.OfferNeedsApproval(entity.Id);

        var resultModel = entity.ToModel();
        await StripCompensationIfNeeded(resultModel);
        return resultModel;
    }

    public async Task<OfferModel> Approve(Guid ticketId, ApproveOfferModel model)
    {
        var offerId = model.OfferId;

        var entity = await LoadTrackedOffer(ticketId, offerId, nameof(Approve));
        RequireStatus(entity, OfferStatusConstants.PendingApproval, nameof(Approve));

        var approverUserId = UserContextService.UserId;

        // Decision 5: separation of duties — the approver must not be the same person who
        // submitted any ScorecardSubmission on this ticket, joined through
        // InterviewKit -> InterviewPanel.
        // (Chunk 51: the query lives in OfferSeparationOfDuties so the email approval links use the very same rule.)
        var hasScorecardConflict = await OfferSeparationOfDuties.HasScorecardConflict(TenantContext, approverUserId, ticketId);

        if (hasScorecardConflict)
            throw new InvalidOperationException(
                $"{nameof(Approve)}: UserId {approverUserId} submitted a scorecard on this ticket and may not also approve its offer (separation of duties).");

        entity.Status = OfferStatusConstants.Approved;
        entity.ApprovedByUserId = approverUserId;
        entity.ApprovedAt = DateTime.UtcNow;

        await TenantContext.SaveChangesAsync();
        await AuditOfferChange(entity);

        var resultModel = entity.ToModel();
        await StripCompensationIfNeeded(resultModel);
        return resultModel;
    }

    public async Task<OfferModel> Reject(Guid ticketId, RejectOfferModel model)
    {
        model.Validate();
        var offerId = model.OfferId;

        var entity = await LoadTrackedOffer(ticketId, offerId, nameof(Reject));
        RequireStatus(entity, OfferStatusConstants.PendingApproval, nameof(Reject));

        // Terminal (Decision 3) — no edit-and-resubmit loop. A staff member who wants to try
        // again creates a new Offer row.
        entity.Status = OfferStatusConstants.Rejected;
        entity.RejectedByUserId = UserContextService.UserId;
        entity.RejectedAt = DateTime.UtcNow;
        entity.RejectionReason = model.RejectionReason;

        await TenantContext.SaveChangesAsync();
        await AuditOfferChange(entity);

        var resultModel = entity.ToModel();
        await StripCompensationIfNeeded(resultModel);
        return resultModel;
    }

    public async Task<OfferModel> Extend(Guid ticketId, ExtendOfferModel model)
    {
        var offerId = model.OfferId;

        var entity = await LoadTrackedOffer(ticketId, offerId, nameof(Extend));
        RequireStatus(entity, OfferStatusConstants.Approved, nameof(Extend));

        if (entity.OfferLetterTemplateId == null)
            throw new InvalidOperationException($"{nameof(Extend)}: Offer {offerId} has no OfferLetterTemplateId set; an offer can't be extended with nothing to send.");

        var template = await TenantContext.OfferLetterTemplate.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == entity.OfferLetterTemplateId)
            .ThrowIfNotFoundAsync(nameof(Extend));

        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticketId);
        var candidate = ticket == null ? null : await TenantContext.Candidate.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.CandidateId);
        var job = ticket == null ? null : await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.JobId);
        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();

        ticket.ThrowIfNotFound(nameof(Extend));
        candidate.ThrowIfNotFound(nameof(Extend));
        job.ThrowIfNotFound(nameof(Extend));
        company.ThrowIfNotFound(nameof(Extend));

        // Decision 7: freeze the rendered letter onto the Offer row itself — a snapshot at send
        // time, never re-rendered later even if the template changes.
        var (subject, body) = offerLetterRenderingService.Render(template, entity, ticket!, candidate!, job!, company!);
        entity.RenderedSubject = subject;
        entity.RenderedBody = body;

        // Decision 8: same 256-bit-random, URL-safe base64 pattern OpaqueTokenGenerator
        // already established for InterviewSlotOffer.Token — reused directly rather than
        // duplicated, since it has nothing InterviewSlotOffer-specific about it.
        entity.Token = OpaqueTokenGenerator.Generate();

        entity.Status = OfferStatusConstants.Extended;
        entity.ExtendedAt = DateTime.UtcNow;

        await TenantContext.SaveChangesAsync();
        await AuditOfferChange(entity);

        // Mobile inbox: the candidate (never throws).
        if (notificationEvents != null)
            await notificationEvents.OfferExtended(entity.Id);

        var resultModel = entity.ToModel();
        await StripCompensationIfNeeded(resultModel);
        return resultModel;
    }

    public async Task<OfferModel> Rescind(Guid ticketId, RescindOfferModel model)
    {
        model.Validate();
        var offerId = model.OfferId;

        var entity = await LoadTrackedOffer(ticketId, offerId, nameof(Rescind));
        RequireStatus(entity, OfferStatusConstants.Extended, nameof(Rescind));

        entity.Status = OfferStatusConstants.Rescinded;
        entity.RescindedAt = DateTime.UtcNow;
        entity.RescindedReason = model.RescindedReason;

        await TenantContext.SaveChangesAsync();
        await AuditOfferChange(entity);

        var resultModel = entity.ToModel();
        await StripCompensationIfNeeded(resultModel);
        return resultModel;
    }

    public async Task<PublicOfferModel> GetByToken(string token)
    {
        var entity = await LoadExtendedOfferByToken(token).ThrowIfNotFoundAsync(nameof(GetByToken));
        return entity.ToPublicModel();
    }

    public async Task<PublicOfferModel> Accept(string token, AcceptOfferModel model)
    {
        model.Validate();

        var entity = await LoadExtendedOfferByToken(token).ThrowIfNotFoundAsync(nameof(Accept));
        return await AcceptCore(entity, model);
    }

    public async Task<PublicOfferModel> AcceptForCandidate(Guid offerId, string candidateEmail, AcceptOfferModel model)
    {
        model.Validate();

        var entity = await LoadOwnedExtendedOffer(offerId, candidateEmail, nameof(AcceptForCandidate));
        return await AcceptCore(entity, model);
    }

    /// <summary>The acceptance itself, shared by the token and the session callers: whoever found the offer has already proved the caller may act on it and that it is
    /// Extended.</summary>
    private async Task<PublicOfferModel> AcceptCore(TenantEntity.Offer entity, AcceptOfferModel model)
    {
        // Decision 9: a typed-name acceptance capture, not a real e-signature product
        // integration. Decision 10: no email, no TicketService.MoveStage call — a staff member
        // sees the offer is Accepted and makes the deliberate MoveStage call themselves.
        entity.Status = OfferStatusConstants.Accepted;
        entity.SignedByName = model.SignedByName;
        entity.SignedAt = DateTime.UtcNow;

        await TenantContext.SaveChangesAsync();
        await AuditOfferChange(entity);

        if (chatNotifier != null)
            await chatNotifier.Notify(new ChatEvent(ChatEventKindConstants.OfferAccepted, entity.TicketId));

        if (notificationEvents != null)
            await notificationEvents.CandidateActed(entity.TicketId, CandidateActionKind.OfferAccepted);

        return entity.ToPublicModel();
    }

    public async Task<PublicOfferModel> Decline(string token, DeclineOfferModel model)
    {
        var entity = await LoadExtendedOfferByToken(token).ThrowIfNotFoundAsync(nameof(Decline));
        return await DeclineCore(entity, model);
    }

    public async Task<PublicOfferModel> DeclineForCandidate(Guid offerId, string candidateEmail, DeclineOfferModel model)
    {
        // The token flow leaves a bad reason id to the foreign key; the session flow answers it as a validation error.
        if (model.OfferDeclineReasonId != null
            && !await TenantContext.OfferDeclineReason.AsNoTracking().AnyAsync(x => x.Id == model.OfferDeclineReasonId))
            throw new RequestValidationException(nameof(DeclineOfferModel.OfferDeclineReasonId), "The decline reason does not exist.");

        var entity = await LoadOwnedExtendedOffer(offerId, candidateEmail, nameof(DeclineForCandidate));
        return await DeclineCore(entity, model);
    }

    /// <summary>The decline itself, shared by the token and the session callers (see <see cref="AcceptCore"/>).</summary>
    private async Task<PublicOfferModel> DeclineCore(TenantEntity.Offer entity, DeclineOfferModel model)
    {
        // Decision 10: no email, no TicketService.MoveStage call.
        entity.Status = OfferStatusConstants.Declined;
        entity.DeclinedAt = DateTime.UtcNow;
        entity.OfferDeclineReasonId = model.OfferDeclineReasonId;

        await TenantContext.SaveChangesAsync();
        await AuditOfferChange(entity);

        if (chatNotifier != null)
            await chatNotifier.Notify(new ChatEvent(ChatEventKindConstants.OfferDeclined, entity.TicketId));

        if (notificationEvents != null)
            await notificationEvents.CandidateActed(entity.TicketId, CandidateActionKind.OfferDeclined);

        return entity.ToPublicModel();
    }

    private static void RequireStatus(TenantEntity.Offer entity, OfferStatusConstants required, string methodName)
    {
        if (entity.Status != required)
            throw new InvalidOperationException($"{methodName}: Offer {entity.Id} is not {required} (current status: {entity.Status}).");
    }

    private async Task<TenantEntity.Offer> LoadTrackedOffer(Guid ticketId, Guid offerId, string methodName)
    {
        var (ticket, job) = await LoadVisibleTicketAndJob(ticketId);
        ticket.ThrowIfNotFound(methodName);
        job.ThrowIfNotFound(methodName);

        var entity = await TenantContext.Offer
            .FirstOrDefaultAsync(x => x.Id == offerId && x.TicketId == ticketId)
            .ThrowIfNotFoundAsync(methodName);

        return entity;
    }

    /// <summary>Confidentiality-aware — no ViewCompensation permission holder sees the fields at
    /// all, mirroring TicketService.StripConfidentialFields' exact pattern applied to this one
    /// model instead of custom-field values (Decision 11).</summary>
    private async Task StripCompensationIfNeeded(OfferModel model)
    {
        if (await jobAuthorizationService.HasTenantWidePermission(UserContextService.UserId, PermissionConstants.ViewCompensation))
            return;

        model.CompensationAmount = null;
        model.CompensationCurrency = null;
    }

    private async Task AuditOfferChange(TenantEntity.Offer entity)
    {
        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == entity.TicketId);
        if (ticket == null)
            return;

        await auditService.Log(
            AuditSubjectTypeConstants.Candidate,
            ticket.CandidateId,
            AuditActionConstants.Update,
            DataClassConstants.Recruiting,
            PurposeCodeConstants.RoutineRecruiting);
    }

    /// <summary>The session flow's lookup: the offer by id, only when its application belongs to the candidate (anything else is a 404, like a wrong token), and a
    /// coded 409 when it is theirs but no longer Extended (already answered, or rescinded), since a signed-in candidate deserves to be told why.</summary>
    private async Task<TenantEntity.Offer> LoadOwnedExtendedOffer(Guid offerId, string candidateEmail, string methodName)
    {
        var email = candidateEmail.Trim().ToLowerInvariant();
        var entity = await TenantContext.Offer
            .FirstOrDefaultAsync(x => x.Id == offerId && x.Ticket!.Candidate!.Email != null && x.Ticket.Candidate.Email.ToLower() == email)
            .ThrowIfNotFoundAsync(methodName);

        if (entity.Status != OfferStatusConstants.Extended)
            throw new ConflictException("offer_not_open", $"This offer can no longer be answered (it is {entity.Status}).");

        return entity;
    }

    /// <summary>Looks up an Offer by Token; returns null (never throws itself — the caller
    /// decides how to surface not-found) unless the offer exists AND is Extended — a wrong token
    /// and a right-token-wrong-status offer (e.g. already Accepted, or Rescinded) must look
    /// identical to an anonymous caller, mirroring InterviewSlotOfferService's own token
    /// discipline exactly (TIER0-CHUNK11B-SPEC.md §0 Decision 8).</summary>
    private async Task<TenantEntity.Offer?> LoadExtendedOfferByToken(string token)
    {
        var entity = await TenantContext.Offer.FirstOrDefaultAsync(x => x.Token == token);

        if (entity == null)
            return null;

        if (entity.Status != OfferStatusConstants.Extended)
            return null;

        return entity;
    }

    /// <summary>Same confidentiality-aware ticket->job load InterviewSchedulingService/
    /// InterviewSlotOfferService already use.</summary>
    private async Task<(TenantEntity.Ticket? Ticket, TenantEntity.Job? Job)> LoadVisibleTicketAndJob(Guid ticketId)
    {
        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticketId);
        var job = ticket == null
            ? null
            : await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.JobId);

        if (job != null && job.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, job.Id))
        {
            ticket = null;
            job = null;
        }

        return (ticket, job);
    }
}
