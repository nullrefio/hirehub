using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Interview.Models;
using Nullref.HireHub.Services.Core.Features.Interview.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Interview.Services;

public interface IInterviewSchedulingService
{
    [QueryMethod]
    Task<ListItemsModel<InterviewPanelModel>> List(Guid ticketId);
    [CommandMethod]
    Task<InterviewPanelModel> Create(Guid ticketId, SaveInterviewPanelModel model);
    [CommandMethod]
    Task<InterviewPanelModel> Update(Guid ticketId, UpdateInterviewSchedulingModel model);
    [CommandMethod]
    Task<InterviewPanelModel> Cancel(Guid ticketId, CancelInterviewSchedulingModel model);

    /// <summary>Same as <see cref="Create"/>, but skips the staff confidentiality gate
    /// (Job.IsConfidential/CanViewConfidentialJob) — for the anonymous, already-token-verified
    /// self-scheduling path only (TIER0-CHUNK10-SPEC.md §0 Decisions 4/5, post-implementation
    /// fix). Job.IsConfidential controls which STAFF members may see a job; it has nothing to do
    /// with whether the specific candidate a staff member already created this offer for may
    /// confirm their own interview by presenting the offer's opaque Token — the same reasoning
    /// AnonymousApplicationService's candidate-facing flow already follows (it never re-applies a
    /// staff confidentiality check to a candidate's own application either). Called ONLY by
    /// InterviewSlotOfferService.SelectSlot, which has already authenticated the caller via the
    /// offer's Token; this is never exposed as a caller-supplied flag on any staff-facing surface
    /// (TicketController keeps calling <see cref="Create"/>, unchanged).</summary>
    Task<InterviewPanelModel> CreateFromSelfScheduling(Guid ticketId, SaveInterviewPanelModel model);
}

/// <summary>
/// Staff-facing (and, via InterviewSlotOfferService.SelectSlot, candidate-triggered) scheduling
/// of InterviewPanel rows (TIER0-CHUNK10-SPEC.md §0 Decision 1). Validates every participant
/// holds Interviewer/HiringManager on the ticket's job (Decision 3), calls ICalendarSyncService
/// on every create/update/cancel, and audits Update/Cancel but deliberately NOT Create (Decision
/// 11) — creating a panel or an offer is not separately audited; only the change to an
/// already-confirmed plan (reschedule, cancel) is judged worth a log entry.
/// </summary>
[ScopedLifetime]
public class InterviewSchedulingService(
    IServiceConfiguration serviceConfiguration,
    IJobAuthorizationService jobAuthorizationService,
    IAuditService auditService,
    ICalendarSyncService calendarSyncService)
    : ServiceBase(serviceConfiguration), IInterviewSchedulingService
{
    public async Task<ListItemsModel<InterviewPanelModel>> List(Guid ticketId)
    {
        var jobId = await LoadVisibleJobId(ticketId);
        if (jobId == null)
            return new ListItemsModel<InterviewPanelModel> { Items = [] };

        return new ListItemsModel<InterviewPanelModel>
        {
            Items = await TenantContext.InterviewPanel.AsNoTracking()
            .Include(x => x.Participants)
            .Where(x => x.TicketId == ticketId)
            .OrderBy(x => x.ScheduledStart)
            .Select(x => x.ToModel())
            .ToListAsync()
        };
    }

    public Task<InterviewPanelModel> Create(Guid ticketId, SaveInterviewPanelModel model)
        => CreateCore(ticketId, model, skipConfidentialityCheck: false, callerName: nameof(Create));

    /// <summary>See the interface doc comment — SelectSlot-only, staff confidentiality gate
    /// skipped deliberately (post-implementation fix, TIER0-CHUNK10-SPEC.md §0 Decisions
    /// 4/5).</summary>
    public Task<InterviewPanelModel> CreateFromSelfScheduling(Guid ticketId, SaveInterviewPanelModel model)
        => CreateCore(ticketId, model, skipConfidentialityCheck: true, callerName: nameof(CreateFromSelfScheduling));

    private async Task<InterviewPanelModel> CreateCore(Guid ticketId, SaveInterviewPanelModel model, bool skipConfidentialityCheck, string callerName)
    {
        model.Validate();

        var (ticket, job) = skipConfidentialityCheck
            ? await LoadTicketAndJob(ticketId)
            : await LoadVisibleTicketAndJob(ticketId);
        ticket.ThrowIfNotFound(callerName);
        job.ThrowIfNotFound(callerName);

        await InterviewParticipantValidator.Validate(TenantContext, job!.Id, model.ParticipantUserIds, callerName);

        var entity = new TenantEntity.InterviewPanel
        {
            TicketId = ticketId,
            Status = InterviewPanelStatusConstants.Scheduled,
            ScheduledStart = model.ScheduledStart,
            ScheduledEnd = model.ScheduledEnd,
            Location = model.Location,
            Notes = model.Notes,
        };

        foreach (var userId in model.ParticipantUserIds)
            entity.Participants.Add(new TenantEntity.InterviewPanelParticipant { UserId = userId });

        TenantContext.InterviewPanel.Add(entity);
        await TenantContext.SaveChangesAsync();

        var resultModel = entity.ToModel();
        await calendarSyncService.Sync(resultModel);

        // Decision 11: Create is deliberately NOT audited — only a change to an already-confirmed
        // plan (Update/Cancel) is.
        return resultModel;
    }

    public async Task<InterviewPanelModel> Update(Guid ticketId, UpdateInterviewSchedulingModel model)
    {
        model.Validate();
        var panelId = model.PanelId;
        var panel = model.Panel;

        var (ticket, job) = await LoadVisibleTicketAndJob(ticketId);
        ticket.ThrowIfNotFound(nameof(Update));
        job.ThrowIfNotFound(nameof(Update));

        await InterviewParticipantValidator.Validate(TenantContext, job!.Id, panel.ParticipantUserIds, nameof(Update));

        var entity = await TenantContext.InterviewPanel
            .Include(x => x.Participants)
            .FirstOrDefaultAsync(x => x.Id == panelId && x.TicketId == ticketId)
            .ThrowIfNotFoundAsync(nameof(Update));

        entity.ScheduledStart = panel.ScheduledStart;
        entity.ScheduledEnd = panel.ScheduledEnd;
        entity.Location = panel.Location;
        entity.Notes = panel.Notes;

        // Replace the participant set wholesale rather than diffing adds/removes — simpler and
        // safer for this small collection (TIER0-CHUNK10-SPEC.md §6).
        foreach (var participant in entity.Participants.ToList())
            TenantContext.InterviewPanelParticipant.Remove(participant);
        entity.Participants.Clear();

        foreach (var userId in panel.ParticipantUserIds)
            entity.Participants.Add(new TenantEntity.InterviewPanelParticipant { UserId = userId });

        await TenantContext.SaveChangesAsync();

        var resultModel = entity.ToModel();
        await calendarSyncService.Sync(resultModel);

        await auditService.Log(
            AuditSubjectTypeConstants.Candidate,
            ticket!.CandidateId,
            AuditActionConstants.Update,
            DataClassConstants.Recruiting,
            PurposeCodeConstants.RoutineRecruiting);

        return resultModel;
    }

    public async Task<InterviewPanelModel> Cancel(Guid ticketId, CancelInterviewSchedulingModel model)
    {
        var panelId = model.PanelId;

        var (ticket, job) = await LoadVisibleTicketAndJob(ticketId);
        ticket.ThrowIfNotFound(nameof(Cancel));
        job.ThrowIfNotFound(nameof(Cancel));

        var entity = await TenantContext.InterviewPanel
            .Include(x => x.Participants)
            .FirstOrDefaultAsync(x => x.Id == panelId && x.TicketId == ticketId)
            .ThrowIfNotFoundAsync(nameof(Cancel));

        // Cancelling twice is a client bug worth surfacing, not a silent no-op.
        if (entity.Status == InterviewPanelStatusConstants.Cancelled)
            throw new ArgumentException($"{nameof(Cancel)}: InterviewPanel {panelId} is already Cancelled.");

        entity.Status = InterviewPanelStatusConstants.Cancelled;
        await TenantContext.SaveChangesAsync();

        await calendarSyncService.Unsync(panelId);

        await auditService.Log(
            AuditSubjectTypeConstants.Candidate,
            ticket!.CandidateId,
            AuditActionConstants.Update,
            DataClassConstants.Recruiting,
            PurposeCodeConstants.RoutineRecruiting);

        return entity.ToModel();
    }

    /// <summary>Same 404-shaped confidentiality rule TicketEmailService.List already uses — a
    /// ticket on a job the caller can't see returns null (empty list to the caller), silently.</summary>
    private async Task<Guid?> LoadVisibleJobId(Guid ticketId)
    {
        var jobId = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.Id == ticketId)
            .Select(x => (Guid?)x.JobId)
            .FirstOrDefaultAsync();

        if (jobId == null)
            return null;

        var jobIsConfidential = await TenantContext.Job.AsNoTracking()
            .Where(x => x.Id == jobId)
            .Select(x => x.IsConfidential)
            .FirstOrDefaultAsync();

        if (jobIsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, jobId.Value))
            return null;

        return jobId;
    }

    /// <summary>Same confidentiality-aware ticket->job load TicketEmailService.Send already
    /// does — a caller who can't see this ticket's job can't schedule its interviews
    /// either. Used by every staff-facing entry point (Create/Update/Cancel).</summary>
    private async Task<(TenantEntity.Ticket? Ticket, TenantEntity.Job? Job)> LoadVisibleTicketAndJob(Guid ticketId)
    {
        var (ticket, job) = await LoadTicketAndJob(ticketId);

        if (job != null && job.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(UserContextService.UserId, job.Id))
        {
            ticket = null;
            job = null;
        }

        return (ticket, job);
    }

    /// <summary>The plain ticket->job load with NO confidentiality gate — used only by
    /// CreateFromSelfScheduling (see that method's doc comment for why bypassing the staff
    /// confidentiality check is correct there, not a hole). Never call this from a staff-facing
    /// path.</summary>
    private async Task<(TenantEntity.Ticket? Ticket, TenantEntity.Job? Job)> LoadTicketAndJob(Guid ticketId)
    {
        var ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticketId);
        var job = ticket == null
            ? null
            : await TenantContext.Job.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticket.JobId);

        return (ticket, job);
    }
}
