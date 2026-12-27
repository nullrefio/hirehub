using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Models;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Models;
using Nullref.HireHub.Services.Core.Features.CandidateMobile.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateMobile.Services;

public interface ICandidateApplicationService
{
    /// <summary>The Home aggregate: agency, "needs your attention" and the live applications, in one call.</summary>
    [QueryMethod]
    Task<CandidateHomeModel> GetHome();

    /// <summary>All the candidate's applications in the agency, newest first.</summary>
    [QueryMethod]
    Task<ListItemsModel<CandidateMobileApplicationModel>> List();

    /// <summary>One application with its status timeline, job details, pending actions and booked interviews. Someone else's application is a 404.</summary>
    [QueryMethod]
    Task<CandidateApplicationDetailModel> Get(Guid ticketId);
}

/// <summary>
/// The candidate app's read side (MOBILE-APP-PLAN.md sections 6.2 and 7.2 CandidateMobile). The candidate is identified only by <see cref="ICandidateContextService"/>
/// (see <see cref="CandidateOwnership"/>); the stage of each application is the candidate-facing one from <see cref="CandidateFacingStatusBuilder"/> and the pending actions
/// are <see cref="CandidatePendingActions"/>, the same code the web hub and the anonymous portal use, so the three can never disagree about what a candidate may know. The
/// timeline is built from TicketStageTransition but only exposes the candidate-facing label and the time: never a note, an actor, an automation flag or an internal-only stage.
/// Every method is a fixed number of queries whatever the number of applications.
/// </summary>
[ScopedLifetime]
public class CandidateApplicationService(
    IServiceConfiguration serviceConfiguration,
    ICandidateContextService candidateContext)
    : ServiceBase(serviceConfiguration), ICandidateApplicationService
{
    /// <summary>How many live applications Home lists.</summary>
    public const int HomeApplicationLimit = 20;

    public async Task<CandidateHomeModel> GetHome()
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId);
        var newest = email == null
            ? null
            : await TenantContext.Candidate.AsNoTracking()
                .Where(x => x.Email != null && x.Email.ToLower() == email)
                .OrderByDescending(x => x.CreatedTimestamp)
                .FirstOrDefaultAsync();
        newest.ThrowIfNotFound(nameof(GetHome));

        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        var applications = await BuildApplications(await LoadTickets(email!, null));

        var attention = applications
            .SelectMany(application => application.PendingActions.Select(action => new CandidateAttentionItemModel
            {
                Kind = action.Kind,
                ReferenceId = action.ReferenceId,
                TicketId = application.Id,
                JobTitle = application.JobTitle,
                ExpiresAt = action.ExpiresAt,
            }))
            .OrderBy(x => x.Kind)
            .ThenBy(x => x.ExpiresAt ?? DateTime.MaxValue)
            .ToList();

        return new CandidateHomeModel
        {
            FirstName = newest!.FirstName,
            CompanyName = company?.Name ?? string.Empty,
            CompanyLogoUrl = company?.LogoUrl,
            CompanyPrimaryColorHex = company?.PrimaryColorHex,
            TenantSlug = candidateContext.Slug ?? string.Empty,
            NeedsAttention = attention,
            ActiveApplications = applications
                .Where(x => x.StageKind is StageKindConstants.Active or StageKindConstants.OnHold)
                .OrderByDescending(x => x.LastUpdatedAt)
                .Take(HomeApplicationLimit)
                .ToList(),
            Availability = await AvailabilityPrompt(email!),
        };
    }

    public async Task<ListItemsModel<CandidateMobileApplicationModel>> List()
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId);
        if (email == null)
            return new ListItemsModel<CandidateMobileApplicationModel> { Items = [] };

        return new ListItemsModel<CandidateMobileApplicationModel> { Items = await BuildApplications(await LoadTickets(email, null)) };
    }

    public async Task<CandidateApplicationDetailModel> Get(Guid ticketId)
    {
        var email = CandidateOwnership.CurrentEmail(candidateContext, UserContextService.TenantId);
        var tickets = email == null ? [] : await LoadTickets(email, ticketId);
        if (tickets.Count == 0)
            throw new EntityNotFoundException(nameof(Get));

        var ticket = tickets[0];
        var application = (await BuildApplications(tickets)).FirstOrDefault();
        var job = await TenantContext.Job.AsNoTracking().Include(x => x.ClientFacility).FirstOrDefaultAsync(x => x.Id == ticket.JobId);
        if (application == null || job == null)
            throw new EntityNotFoundException(nameof(Get));

        var now = DateTime.UtcNow;
        var interviews = await TenantContext.InterviewPanel.AsNoTracking()
            .Where(x => x.TicketId == ticket.Id && x.Status == InterviewPanelStatusConstants.Scheduled && x.ScheduledEnd > now)
            .OrderBy(x => x.ScheduledStart)
            .Select(x => new CandidateUpcomingInterviewModel { ScheduledStart = x.ScheduledStart, ScheduledEnd = x.ScheduledEnd, Location = x.Location })
            .ToListAsync();

        return new CandidateApplicationDetailModel
        {
            Application = application,
            Job = new CandidateJobDetailsModel
            {
                JobId = job.Id,
                Title = job.Title,
                Facility = job.Facility,
                FacilityId = job.FacilityId,
                ClientId = job.ClientFacility?.ClientId,
                Location = job.Location,
                Specialty = job.Specialty,
                EmploymentType = job.EmploymentType,
                Shift = job.Shift,
                StartDate = job.StartDate,
                DurationWeeks = job.DurationWeeks,
                Summary = job.Summary,
                Description = job.Description,
            },
            Timeline = await BuildTimeline(ticket, application),
            UpcomingInterviews = interviews,
            CredentialChecklist = (await CredentialChecklists.Build(TenantContext, email, [job.Id], CandidateCredentialToday())).GetValueOrDefault(job.Id) ?? new CredentialChecklistModel(),
        };
    }

    private static DateOnly CandidateCredentialToday() => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>Only a candidate who filled their availability in can be asked "Is this still right?".</summary>
    private async Task<CandidateAvailabilityPromptModel> AvailabilityPrompt(string email)
    {
        var partyId = await MobileSessionEngine.FindCandidatePartyId(TenantContext, email);
        var confirmedAt = partyId == null
            ? null
            : await TenantContext.CandidateAvailability.AsNoTracking().Where(x => x.PartyId == partyId).Select(x => (DateTime?)x.ConfirmedAt).FirstOrDefaultAsync();
        return new CandidateAvailabilityPromptModel
        {
            HasAvailability = confirmedAt != null,
            ConfirmedAt = confirmedAt,
            IsStale = confirmedAt != null && AvailabilityRules.IsStale(confirmedAt.Value, DateTime.UtcNow),
        };
    }

    /// <summary>The candidate's tickets (every Candidate row of their email), newest first; optionally just one. Ownership is decided here, in the query.</summary>
    private async Task<List<TenantEntity.Ticket>> LoadTickets(string email, Guid? ticketId)
    {
        var query = CandidateOwnership.Tickets(TenantContext.Ticket.AsNoTracking(), email);
        if (ticketId != null)
            query = query.Where(x => x.Id == ticketId);

        return await query.OrderByDescending(x => x.CreatedTimestamp).ToListAsync();
    }

    /// <summary>One model per ticket whose job and stage still exist (a ticket that cannot be described to the candidate is skipped, like the web hub does), in the
    /// order of <paramref name="tickets"/>.</summary>
    private async Task<List<CandidateMobileApplicationModel>> BuildApplications(IReadOnlyList<TenantEntity.Ticket> tickets)
    {
        if (tickets.Count == 0)
            return [];

        var ticketIds = tickets.Select(x => x.Id).ToList();
        var jobIds = tickets.Select(x => x.JobId).Distinct().ToList();
        var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
        var statuses = await CandidateFacingStatusBuilder.Build(TenantContext, tickets, company?.ShowOutcomeReasonToCandidates ?? false);
        var places = await TenantContext.Job.AsNoTracking()
            .Where(x => jobIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Facility, x.FacilityId, ClientId = x.ClientFacility != null ? (Guid?)x.ClientFacility.ClientId : null, x.Location })
            .ToDictionaryAsync(x => x.Id);

        var now = DateTime.UtcNow;
        var slotOffers = await CandidatePendingActions.OpenSlotOffers(TenantContext, ticketIds, now);
        var offers = await CandidatePendingActions.ExtendedOffers(TenantContext, ticketIds);

        var result = new List<CandidateMobileApplicationModel>();
        foreach (var ticket in tickets)
        {
            if (!statuses.TryGetValue(ticket.Id, out var status))
                continue;

            places.TryGetValue(ticket.JobId, out var place);
            result.Add(new CandidateMobileApplicationModel
            {
                Id = ticket.Id,
                JobTitle = status.JobTitle,
                Facility = place?.Facility,
                FacilityId = place?.FacilityId,
                ClientId = place?.ClientId,
                Location = place?.Location,
                StageLabel = status.StageLabel,
                StageKind = status.StageKind,
                AppliedAt = ticket.CreatedTimestamp,
                LastUpdatedAt = ticket.CurrentStageEnteredAt,
                ContactName = status.ContactName,
                ContactEmail = status.ContactEmail,
                OutcomeReasonName = status.OutcomeReasonName,
                PendingActions = slotOffers
                    .Where(x => x.TicketId == ticket.Id)
                    .Select(x => new CandidateAttentionActionModel { Kind = CandidatePendingActionKindConstants.ScheduleInterview, ReferenceId = x.Id, ExpiresAt = x.ExpiresAt })
                    .Concat(offers
                        .Where(x => x.TicketId == ticket.Id)
                        .Select(x => new CandidateAttentionActionModel { Kind = CandidatePendingActionKindConstants.RespondToOffer, ReferenceId = x.Id }))
                    .ToList(),
            });
        }

        return result;
    }

    /// <summary>The candidate-facing steps, oldest first. A transition shows when its target stage has a CandidateFacingName (null means internal) or is an outcome stage
    /// (Hired, Rejected, Withdrawn: the candidate must be told, and the label falls back to the Kind text like the portal); skipped-over synthetic rows never show;
    /// consecutive steps with the same label collapse into the first. A ticket with no visible step (data older than the transition log) gets its current stage as the
    /// one step. Notes, actors, automation flags and reasons are never read into the result.</summary>
    private async Task<List<CandidateTimelineEntryModel>> BuildTimeline(TenantEntity.Ticket ticket, CandidateMobileApplicationModel application)
    {
        var transitions = await TenantContext.TicketStageTransition.AsNoTracking()
            .Where(x => x.TicketId == ticket.Id && !x.WasSkipped)
            .OrderBy(x => x.OccurredAt).ThenBy(x => x.CreatedTimestamp)
            .Select(x => new { x.ToStageId, x.OccurredAt })
            .ToListAsync();

        var stageIds = transitions.Select(x => x.ToStageId).Distinct().ToList();
        var stages = await TenantContext.PipelineStage.AsNoTracking()
            .Where(x => stageIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id);

        var entries = new List<CandidateTimelineEntryModel>();
        foreach (var transition in transitions)
        {
            if (!stages.TryGetValue(transition.ToStageId, out var stage))
                continue;

            var isOutcome = stage.Kind is StageKindConstants.Hired or StageKindConstants.Rejected or StageKindConstants.Withdrawn;
            if (string.IsNullOrEmpty(stage.CandidateFacingName) && !isOutcome)
                continue;

            var label = CandidateFacingStatusBuilder.ResolveStageLabel(stage);
            if (entries.Count > 0 && entries[^1].Label == label)
                continue;

            entries.Add(new CandidateTimelineEntryModel { Label = label, Kind = stage.Kind, OccurredAt = transition.OccurredAt });
        }

        if (entries.Count == 0)
            entries.Add(new CandidateTimelineEntryModel { Label = application.StageLabel, Kind = application.StageKind, OccurredAt = application.LastUpdatedAt });

        return entries;
    }
}
