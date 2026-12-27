using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Interview.Models;
using Nullref.HireHub.Services.Core.Features.Interview.Utilities;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Interview.Services;

public interface IInterviewSlotOfferService
{
    [QueryMethod]
    Task<ListItemsModel<InterviewSlotOfferModel>> List(Guid ticketId);
    Task<InterviewSlotOfferModel> Get(Guid ticketId, Guid offerId);
    [CommandMethod]
    Task<InterviewSlotOfferModel> Create(Guid ticketId, SaveInterviewSlotOfferModel model);
    [CommandMethod]
    Task<InterviewSlotOfferModel> Cancel(Guid ticketId, CancelInterviewSlotOfferModel model);

    // Public (token-keyed, no ticketId — the token IS the caller's only credential):
    [QueryMethod]
    Task<PublicInterviewSlotOfferModel> GetByToken(string token);
    [CommandMethod]
    Task<PublicInterviewConfirmationModel> SelectSlot(string token, SelectInterviewSlotModel model);

    // Session-authorised (the mobile app's candidate): the same slot pick as the token flow above, running the same core, but the candidate proves ownership of the
    // offer's application by their session identity (normalized email) instead of holding the token. Answers a closed offer (already picked, cancelled, expired) with a
    // coded 409 instead of the token flow's indistinguishable 404. Not attributed: called by CandidateMobile's interview service, which resolves the identity.
    Task<PublicInterviewConfirmationModel> SelectSlotForCandidate(Guid offerId, string candidateEmail, SelectInterviewSlotModel model);
}

/// <summary>
/// Staff-facing CRUD over InterviewSlotOffer plus the anonymous, token-keyed public flow
/// (TIER0-CHUNK10-SPEC.md §0 Decision 4/5). SelectSlot delegates the actual panel creation to
/// IInterviewSchedulingService.Create rather than duplicating its participant-loading/calendar-
/// sync logic (spec §6's own instruction).
/// </summary>
[ScopedLifetime]
public class InterviewSlotOfferService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IInterviewSchedulingService interviewSchedulingService,
    INotificationEvents? notificationEvents)
    : ServiceBase(serviceConfiguration), IInterviewSlotOfferService
{
    /// <summary>Without mobile notifications (tests): nothing is written to the notification inbox. DI uses the constructor with the events.</summary>
    public InterviewSlotOfferService(
        IServiceConfiguration serviceConfiguration,
        IJobAuthorizationService jobAuthorizationService,
        IInterviewSchedulingService interviewSchedulingService)
        : this(serviceConfiguration, jobAuthorizationService, interviewSchedulingService, null)
    {
    }

    public async Task<ListItemsModel<InterviewSlotOfferModel>> List(Guid ticketId)
    {
        var visible = await IsTicketVisible(ticketId);
        if (!visible)
            return new ListItemsModel<InterviewSlotOfferModel> { Items = [] };

        return new ListItemsModel<InterviewSlotOfferModel>
        {
            Items = await TenantContext.InterviewSlotOffer.AsNoTracking()
            .Include(x => x.Options)
            .Where(x => x.TicketId == ticketId)
            .OrderByDescending(x => x.ExpiresAt)
            .Select(x => x.ToModel())
            .ToListAsync()
        };
    }

    public async Task<InterviewSlotOfferModel> Get(Guid ticketId, Guid offerId)
    {
        var visible = await IsTicketVisible(ticketId);

        TenantEntity.InterviewSlotOffer? entity = null;
        if (visible)
        {
            entity = await TenantContext.InterviewSlotOffer.AsNoTracking()
                .Include(x => x.Options)
                .FirstOrDefaultAsync(x => x.Id == offerId && x.TicketId == ticketId);
        }

        entity.ThrowIfNotFound(nameof(Get));
        return entity!.ToModel();
    }

    public async Task<InterviewSlotOfferModel> Create(Guid ticketId, SaveInterviewSlotOfferModel model)
    {
        model.Validate();

        var (ticket, job) = await LoadVisibleTicketAndJob(ticketId);
        ticket.ThrowIfNotFound(nameof(Create));
        job.ThrowIfNotFound(nameof(Create));

        await InterviewParticipantValidator.Validate(TenantContext, job!.Id, model.ParticipantUserIds, nameof(Create));

        var entity = new TenantEntity.InterviewSlotOffer
        {
            TicketId = ticketId,
            Token = OpaqueTokenGenerator.Generate(),
            Status = InterviewSlotOfferStatusConstants.Open,
            ExpiresAt = model.ExpiresAt,
            CreatedByUserId = UserContextService.UserId,
            ParticipantUserIds = model.ParticipantUserIds.ToArray(),
        };

        foreach (var option in model.Options)
            entity.Options.Add(new TenantEntity.InterviewSlotOption { Start = option.Start, End = option.End, WasSelected = false });

        TenantContext.InterviewSlotOffer.Add(entity);
        await TenantContext.SaveChangesAsync();

        // Mobile inbox: the candidate is invited to pick a time (never throws).
        if (notificationEvents != null)
            await notificationEvents.SlotOfferCreated(entity.Id);

        return entity.ToModel();
    }

    public async Task<InterviewSlotOfferModel> Cancel(Guid ticketId, CancelInterviewSlotOfferModel model)
    {
        var offerId = model.OfferId;

        var visible = await IsTicketVisible(ticketId);

        TenantEntity.InterviewSlotOffer? entity = null;
        if (visible)
        {
            entity = await TenantContext.InterviewSlotOffer
                .Include(x => x.Options)
                .FirstOrDefaultAsync(x => x.Id == offerId && x.TicketId == ticketId);
        }

        entity.ThrowIfNotFound(nameof(Cancel));

        // An already-fulfilled offer has already become a real panel (cancel that instead), and
        // cancelling an already-cancelled offer is a no-op worth rejecting, not silently
        // accepting.
        if (entity!.Status != InterviewSlotOfferStatusConstants.Open)
            throw new ArgumentException($"{nameof(Cancel)}: InterviewSlotOffer {offerId} is not Open (current status: {entity.Status}).");

        entity.Status = InterviewSlotOfferStatusConstants.Cancelled;
        await TenantContext.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<PublicInterviewSlotOfferModel> GetByToken(string token)
    {
        var entity = await LoadOpenUnexpiredOfferByToken(token).ThrowIfNotFoundAsync(nameof(GetByToken));

        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == entity.TicketId);
        var job = ticket == null ? null : await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.JobId);
        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();

        return new PublicInterviewSlotOfferModel
        {
            Status = entity.Status,
            ExpiresAt = entity.ExpiresAt,
            JobTitle = job?.Title ?? string.Empty,
            CompanyName = company?.Name ?? string.Empty,
            Options = entity.Options.Select(x => x.ToModel()).ToList(),
        };
    }

    public async Task<PublicInterviewConfirmationModel> SelectSlot(string token, SelectInterviewSlotModel model)
    {
        model.Validate();

        var entity = await LoadOpenUnexpiredOfferByToken(token).ThrowIfNotFoundAsync(nameof(SelectSlot));
        return await SelectSlotCore(entity, model);
    }

    public async Task<PublicInterviewConfirmationModel> SelectSlotForCandidate(Guid offerId, string candidateEmail, SelectInterviewSlotModel model)
    {
        model.Validate();

        var email = candidateEmail.Trim().ToLowerInvariant();
        var entity = await TenantContext.InterviewSlotOffer
            .Include(x => x.Options)
            .FirstOrDefaultAsync(x => x.Id == offerId && x.Ticket!.Candidate!.Email != null && x.Ticket.Candidate.Email.ToLower() == email)
            .ThrowIfNotFoundAsync(nameof(SelectSlotForCandidate));

        if (entity.Status != InterviewSlotOfferStatusConstants.Open)
            throw new ConflictException("slot_offer_closed", $"This interview offer can no longer be answered (it is {entity.Status}).");
        if (entity.ExpiresAt <= DateTime.UtcNow)
            throw new ConflictException("slot_offer_expired", "This interview offer has expired.");

        // The token flow leaves a tampered option id to the core's ArgumentException (a 500 on the web); the app is told it is a validation error.
        if (entity.Options.All(x => x.Id != model.InterviewSlotOptionId))
            throw new RequestValidationException(nameof(SelectInterviewSlotModel.InterviewSlotOptionId), "The time does not belong to this interview offer.");

        return await SelectSlotCore(entity, model);
    }

    /// <summary>The slot pick itself, shared by the token and the session callers: whoever found the offer has already proved the caller may act on it and that it is
    /// Open and unexpired.</summary>
    private async Task<PublicInterviewConfirmationModel> SelectSlotCore(TenantEntity.InterviewSlotOffer entity, SelectInterviewSlotModel model)
    {
        // A tampered id from someone else's offer is a client bug, not a 404.
        var option = entity.Options.FirstOrDefault(x => x.Id == model.InterviewSlotOptionId);
        if (option == null)
            throw new ArgumentException($"{nameof(SelectSlot)}: InterviewSlotOption {model.InterviewSlotOptionId} does not belong to this offer.");

        option.WasSelected = true;

        // TIER0-CHUNK10-SPEC.md §0 Decisions 4/5, post-implementation fix: CreateFromSelfScheduling
        // (not Create) deliberately skips InterviewSchedulingService's staff confidentiality gate.
        // The offer's opaque Token is this caller's credential, already verified by
        // LoadOpenUnexpiredOfferByToken above — Job.IsConfidential controls which STAFF members
        // can see a job, and has nothing to do with whether the specific candidate this offer was
        // created for may confirm their own interview (same reasoning
        // AnonymousApplicationService's candidate-facing flow already follows).
        var panel = await interviewSchedulingService.CreateFromSelfScheduling(entity.TicketId, new SaveInterviewPanelModel
        {
            ScheduledStart = option.Start,
            ScheduledEnd = option.End,
            Location = null,
            Notes = null,
            ParticipantUserIds = entity.ParticipantUserIds.ToList(),
        });

        var panelEntity = await TenantContext.InterviewPanel.FirstOrDefaultAsync(x => x.Id == panel.Id);
        panelEntity!.InterviewSlotOfferId = entity.Id;

        entity.Status = InterviewSlotOfferStatusConstants.Fulfilled;

        await TenantContext.SaveChangesAsync();

        // Mobile inbox: the job's owners hear that the candidate picked a time (never throws).
        if (notificationEvents != null)
            await notificationEvents.CandidateActed(entity.TicketId, CandidateActionKind.SlotSelected);

        return new PublicInterviewConfirmationModel
        {
            ScheduledStart = panel.ScheduledStart,
            ScheduledEnd = panel.ScheduledEnd,
            Location = panel.Location,
        };
    }

    /// <summary>Looks up by Token; returns null (never throws itself — the caller decides how to
    /// surface not-found) unless the offer exists, is Open, and is unexpired — a stale/cancelled/
    /// expired link must look identical to a wrong one to an anonymous caller (TIER0-CHUNK10-SPEC.md
    /// §6), so this collapses all three reasons into the same null result.</summary>
    private async Task<TenantEntity.InterviewSlotOffer?> LoadOpenUnexpiredOfferByToken(string token)
    {
        var entity = await TenantContext.InterviewSlotOffer
            .Include(x => x.Options)
            .FirstOrDefaultAsync(x => x.Token == token);

        if (entity == null)
            return null;

        if (entity.Status != InterviewSlotOfferStatusConstants.Open)
            return null;

        if (entity.ExpiresAt <= DateTime.UtcNow)
            return null;

        return entity;
    }

    private async Task<bool> IsTicketVisible(Guid ticketId)
    {
        var jobId = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.Id == ticketId)
            .Select(x => (Guid?)x.JobId)
            .FirstOrDefaultAsync();

        if (jobId == null)
            return false;

        var jobIsConfidential = await TenantContext.Job.AsNoTracking()
            .Where(x => x.Id == jobId)
            .Select(x => x.IsConfidential)
            .FirstOrDefaultAsync();

        if (jobIsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, jobId.Value))
            return false;

        return true;
    }

    /// <summary>Same confidentiality-aware ticket->job load InterviewSchedulingService already
    /// uses.</summary>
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
