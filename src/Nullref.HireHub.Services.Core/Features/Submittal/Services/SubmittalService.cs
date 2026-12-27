using Microsoft.Extensions.Logging;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using Nullref.HireHub.Services.Core.Features.Workflow.Services;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Submittal.Services;

public interface ISubmittalService
{
    /// <summary>The ticket's submittals, newest first, with the job's facility and client and the contact to pre-select. A ticket the caller may not see (job access, confidential job) is a 404; a ticket with no submittal is a 200 with no items.
    /// Presented rates are null without ViewRates.</summary>
    [QueryMethod]
    Task<TicketSubmittalsModel> ListForTicket(Guid ticketId);

    /// <summary>A page of submittals across tickets (Chunk 58b), newest first (oldest first when only the waiting ones are asked for, so the longest wait is on top). Limited to the tickets the caller may see on the board (a confidential job
    /// is left out for someone who cannot see it). Each row says whether it is awaiting the client and whether it is "No reply" under <c>Company.SubmittalFeedbackHours</c>. Never carries a rate.</summary>
    [QueryMethod]
    Task<PaginatedResponseModel<SubmittalListItemModel>> List(SubmittalListQueryModel query);

    /// <summary>Records a submittal by hand (the ticket drawer): the candidate was sent to a client contact. A missing contact falls back to the facility's primary contact. 422 <c>contact_not_found</c> / <c>contact_inactive</c> /
    /// <c>contact_not_at_client</c>; rates need ViewRates (403 <c>view_rates_required</c>). Audited.</summary>
    [CommandMethod]
    Task<SubmittalModel> Create(Guid ticketId, SubmittalDetailsModel model);

    /// <summary>Records what the client said: the new status and an optional note. The response time is stamped with the first answer (every status except Sent and Withdrawn, an agency action, not an answer); a later answer keeps it, and Sent clears it. 404 for an unknown submittal. Audited.</summary>
    [CommandMethod]
    Task<SubmittalModel> UpdateStatus(Guid ticketId, Guid submittalId, UpdateSubmittalStatusModel model);

    /// <summary>Chunk 58c: has the ticket's candidate (or another record with the same email) already been submitted to the job's client inside <c>Company.SubmittalOwnershipDays</c>? Newest first, at most 5; a withdrawn submittal does not count; a confidential
    /// job's title is left out for a caller who cannot see it. <c>IsBlocked</c> says the company refuses it (<c>BlockDuplicateSubmittals</c>). A ticket the caller may not see is a 404; a job without a client is a 200 with no items.</summary>
    [QueryMethod]
    Task<SubmittalDuplicateCheckModel> CheckDuplicates(Guid ticketId);

    /// <summary>The CreateSubmittal transition effect: records the submittal for the move that has just entered a Submitted-to-client stage. Returns the new id, or null when nothing was created (the ticket is gone).
    /// Internal caller only: no permission or visibility check (the move was already allowed), no command. A contact that does not validate falls back to the facility's primary contact, and rates from an actor without ViewRates are dropped
    /// (the move itself refuses both before it happens; this is the backstop for automation and bulk moves).</summary>
    Task<Guid?> CreateFromMove(Guid ticketId, Guid actorUserId, SubmittalDetailsModel? details);
}

/// <summary>
/// Submittals (Chunk 58a, AGENCY-WORKFLOW-PLAN.md): a candidate sent to a client contact for a job, and what the client said. Keyed by the ticket and gated by <see cref="TicketVisibility"/> like the assignment, so a submittal
/// on a confidential job is a 404 to someone who cannot see the job. <b>Rates</b> are returned only to a caller who holds ViewRates tenant-wide and accepted only from one. Every change is audited. Write only here.
/// </summary>
[ScopedLifetime]
public class SubmittalService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, IAuditService auditService, ITransitionRuleEvaluationService transitionRuleEvaluationService)
    : ServiceBase(serviceConfiguration), ISubmittalService
{
    /// <summary>"Now" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateTime NowUtc() => DateTime.UtcNow;

    public async Task<PaginatedResponseModel<SubmittalListItemModel>> List(SubmittalListQueryModel query)
    {
        query.Validate();

        var userId = UserContextService.UserId;
        var now = NowUtc();
        var pageSize = query.PageSize < 1 ? 10 : Math.Min(query.PageSize, 200);
        var pageNumber = Math.Max(query.PageNumber, 1);
        var feedbackHours = await SubmittalQueries.FeedbackHours(TenantContext);

        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, userId);
        var visibleTicketIds = visibility.Apply(TenantContext.Ticket.AsNoTracking()).Select(t => t.Id);
        var source = TenantContext.Submittal.AsNoTracking().Where(s => visibleTicketIds.Contains(s.TicketId));

        if (query.Mine == true)
        {
            var myTicketIds = SubmittalQueries.MyTickets(TenantContext, visibility, userId).Select(t => t.Id);
            source = source.Where(s => s.SubmittedByUserId == userId || myTicketIds.Contains(s.TicketId));
        }

        if (query.NoReply == true)
            source = SubmittalQueries.NoReply(source, now, feedbackHours);
        else if (query.Awaiting == true)
            source = SubmittalQueries.Awaiting(source);

        if (query.Status is { } status)
            source = source.Where(s => s.Status == status);
        if (query.ClientId is { } clientId)
            source = source.Where(s => s.Ticket!.Job!.FacilityId != null && s.Ticket.Job.ClientFacility!.ClientId == clientId);
        if (query.From is { } from)
            source = source.Where(s => s.SubmittedAt >= from);
        if (query.To is { } to)
            source = source.Where(s => s.SubmittedAt < to);

        var search = query.Search?.Trim().ToLower();
        if (!string.IsNullOrEmpty(search))
        {
            source = source.Where(s =>
                (s.Ticket!.Candidate!.FirstName + " " + s.Ticket.Candidate.LastName).ToLower().Contains(search)
                || s.Ticket.Job!.Title.ToLower().Contains(search)
                || (s.Ticket.Job.ClientFacility != null && (s.Ticket.Job.ClientFacility.Name.ToLower().Contains(search) || s.Ticket.Job.ClientFacility.Client!.Name.ToLower().Contains(search)))
                || (s.Ticket.Job.ClientFacility == null && s.Ticket.Job.Facility != null && s.Ticket.Job.Facility.ToLower().Contains(search)));
        }

        var total = await source.CountAsync();
        var waitingFirst = query.NoReply == true || query.Awaiting == true;
        var ordered = waitingFirst
            ? source.OrderBy(s => s.SubmittedAt).ThenBy(s => s.Id)
            : source.OrderByDescending(s => s.SubmittedAt).ThenByDescending(s => s.Id);

        var rows = total == 0
            ? []
            : await ordered.Skip((pageNumber - 1) * pageSize).Take(pageSize)
                .Select(s => new ListRow
                {
                    Id = s.Id,
                    TicketId = s.TicketId,
                    CandidateId = s.Ticket!.CandidateId,
                    CandidateFirst = s.Ticket.Candidate!.FirstName,
                    CandidateLast = s.Ticket.Candidate.LastName,
                    JobId = s.Ticket.JobId,
                    JobTitle = s.Ticket.Job!.Title,
                    FacilityId = s.Ticket.Job.FacilityId,
                    FacilityName = s.Ticket.Job.ClientFacility != null ? s.Ticket.Job.ClientFacility.Name : s.Ticket.Job.Facility,
                    ClientId = s.Ticket.Job.ClientFacility != null ? s.Ticket.Job.ClientFacility.ClientId : (Guid?)null,
                    ClientName = s.Ticket.Job.ClientFacility != null ? s.Ticket.Job.ClientFacility.Client!.Name : null,
                    ClientContactId = s.ClientContactId,
                    ContactFirst = s.ClientContact != null ? s.ClientContact.FirstName : null,
                    ContactLast = s.ClientContact != null ? s.ClientContact.LastName : null,
                    SubmittedAt = s.SubmittedAt,
                    SubmittedByUserId = s.SubmittedByUserId,
                    Status = s.Status,
                    ClientRespondedAt = s.ClientRespondedAt,
                    ClientResponseNote = s.ClientResponseNote,
                })
                .ToListAsync();

        var userIds = rows.Select(x => x.SubmittedByUserId).Distinct().ToList();
        var users = userIds.Count == 0
            ? []
            : (await TenantContext.UserAccount.AsNoTracking()
                    .Where(x => userIds.Contains(x.UserId))
                    .Select(x => new { x.UserId, x.FirstName, x.LastName })
                    .ToListAsync())
                .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());

        return new PaginatedResponseModel<SubmittalListItemModel>
        {
            Items = rows.Select(x =>
            {
                var awaiting = SubmittalRules.IsAwaitingClient(x.Status);
                return new SubmittalListItemModel
                {
                    Id = x.Id,
                    TicketId = x.TicketId,
                    CandidateId = x.CandidateId,
                    CandidateName = $"{x.CandidateFirst} {x.CandidateLast}".Trim(),
                    JobId = x.JobId,
                    JobTitle = x.JobTitle,
                    FacilityId = x.FacilityId,
                    FacilityName = x.FacilityName,
                    ClientId = x.ClientId,
                    ClientName = x.ClientName,
                    ClientContactId = x.ClientContactId,
                    ContactName = x.ContactFirst == null ? null : $"{x.ContactFirst} {x.ContactLast}".Trim(),
                    SubmittedAt = x.SubmittedAt,
                    SubmittedByUserId = x.SubmittedByUserId,
                    SubmittedByName = users.GetValueOrDefault(x.SubmittedByUserId),
                    Status = x.Status,
                    ClientRespondedAt = x.ClientRespondedAt,
                    ClientResponseNote = x.ClientResponseNote,
                    IsAwaiting = awaiting,
                    IsNoReply = SubmittalRules.IsNoReply(x.Status, x.SubmittedAt, now, feedbackHours),
                    DaysWaiting = awaiting ? SubmittalRules.DaysWaiting(x.SubmittedAt, now) : null,
                };
            }).ToList(),
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalItems = total,
            Search = query.Search,
        };
    }

    public async Task<TicketSubmittalsModel> ListForTicket(Guid ticketId)
    {
        var ticket = await LoadVisibleTicket(ticketId, nameof(ListForTicket));
        var entities = await TenantContext.Submittal.AsNoTracking()
            .Where(x => x.TicketId == ticketId)
            .OrderByDescending(x => x.SubmittedAt).ThenByDescending(x => x.CreatedTimestamp)
            .ToListAsync();

        var result = new TicketSubmittalsModel
        {
            TicketId = ticketId,
            CanViewRates = await CanViewRates(UserContextService.UserId),
            FacilityId = ticket.FacilityId,
            Items = await ToModels(entities, UserContextService.UserId),
        };

        if (ticket.FacilityId != null)
        {
            var facility = await TenantContext.Facility.AsNoTracking()
                .Where(x => x.Id == ticket.FacilityId)
                .Select(x => new { x.Name, x.ClientId, ClientName = x.Client!.Name })
                .FirstOrDefaultAsync();
            result.FacilityName = facility?.Name;
            result.ClientId = facility?.ClientId;
            result.ClientName = facility?.ClientName;
            result.SuggestedContactId = await SubmittalContacts.Suggest(TenantContext, ticket.FacilityId);
        }

        return result;
    }

    public async Task<SubmittalDuplicateCheckModel> CheckDuplicates(Guid ticketId)
    {
        await LoadVisibleTicket(ticketId, nameof(CheckDuplicates));
        var (days, block) = await SubmittalDuplicates.LoadSettings(TenantContext);
        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, UserContextService.UserId);
        var result = await SubmittalDuplicates.Find(TenantContext, ticketId, NowUtc(), days, visibility);
        result.BlockDuplicates = block;
        result.IsBlocked = block && result.Items.Count > 0;
        return result;
    }

    public async Task<SubmittalModel> Create(Guid ticketId, SubmittalDetailsModel model)
    {
        model.Validate();
        var userId = UserContextService.UserId;
        var canViewRates = await CanViewRates(userId);
        if (!canViewRates && model.HasAnyRate())
            throw new CodedForbiddenException("view_rates_required", "Pay and bill rates need the View Rates permission.");

        var ticket = await LoadVisibleTicket(ticketId, nameof(Create));
        var contactId = model.ClientContactId;
        if (contactId != null)
            await SubmittalContacts.Validate(TenantContext, ticket.FacilityId, contactId.Value);
        else
            contactId = await SubmittalContacts.Suggest(TenantContext, ticket.FacilityId);

        // Chunk 67b: Do Not Return at this job's facility, or at its client. Always on. A staff screen, so the message names the facility. (CreateFromMove needs no check: the move that triggers it was already refused.)
        var doNotReturn = await DoNotReturnLookup.ForTicket(TenantContext, ticketId);
        if (doNotReturn.Count > 0)
            throw new CodedUnprocessableException("do_not_return", DoNotReturnLookup.Message(doNotReturn[0]));

        // Chunk 58c: the workflow engine's duplicate policy (the same check a move into Submitted-to-client runs). Off by default, in which case the dialog and the drawer have already warned.
        var policy = await transitionRuleEvaluationService.EvaluateDuplicateSubmittalPolicy(ticketId);
        if (!policy.Passed)
            throw new CodedUnprocessableException("transition_rule_failed", string.Join(" ", policy.FailureMessages));

        var entity = Build(ticketId, userId, contactId, model, canViewRates);
        TenantContext.Submittal.Add(entity);
        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.Submittal, entity.Id, AuditActionConstants.Create, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        return (await ToModels([entity], userId)).Single();
    }

    public async Task<SubmittalModel> UpdateStatus(Guid ticketId, Guid submittalId, UpdateSubmittalStatusModel model)
    {
        model.Validate();
        await LoadVisibleTicket(ticketId, nameof(UpdateStatus));

        var entity = await TenantContext.Submittal
            .FirstOrDefaultAsync(x => x.Id == submittalId && x.TicketId == ticketId)
            ?? throw new EntityNotFoundException(nameof(UpdateStatus));

        entity.Status = model.Status;
        entity.ClientResponseNote = Clean(model.ResponseNote);
        entity.ClientRespondedAt = SubmittalRules.RespondedAtAfter(model.Status, entity.ClientRespondedAt, DateTime.UtcNow);
        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.Submittal, entity.Id, AuditActionConstants.Update, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        return (await ToModels([entity], UserContextService.UserId)).Single();
    }

    public async Task<Guid?> CreateFromMove(Guid ticketId, Guid actorUserId, SubmittalDetailsModel? details)
    {
        var facilityId = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.Id == ticketId)
            .Select(x => new { x.Id, x.Job!.FacilityId })
            .FirstOrDefaultAsync();
        if (facilityId == null)
            return null;

        details ??= new SubmittalDetailsModel();
        var canViewRates = await CanViewRates(actorUserId);

        var contactId = details.ClientContactId;
        if (contactId != null)
        {
            try
            {
                await SubmittalContacts.Validate(TenantContext, facilityId.FacilityId, contactId.Value);
            }
            catch (CodedUnprocessableException ex)
            {
                _logger.LogWarning("SubmittalService.CreateFromMove: contact {ContactId} for ticket {TicketId} refused ({Code}); using the facility's primary contact.", contactId, ticketId, ex.Code);
                contactId = null;
            }
        }

        contactId ??= await SubmittalContacts.Suggest(TenantContext, facilityId.FacilityId);

        var entity = Build(ticketId, actorUserId, contactId, details, canViewRates);
        TenantContext.Submittal.Add(entity);
        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.Submittal, entity.Id, AuditActionConstants.Create, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        return entity.Id;
    }

    private static TenantEntity.Submittal Build(Guid ticketId, Guid userId, Guid? contactId, SubmittalDetailsModel model, bool canViewRates) => new()
    {
        TicketId = ticketId,
        ClientContactId = contactId,
        SubmittedAt = DateTime.UtcNow,
        SubmittedByUserId = userId,
        Note = Clean(model.Note),
        BillRatePresented = canViewRates ? model.BillRatePresented : null,
        PayRatePresented = canViewRates ? model.PayRatePresented : null,
        Status = SubmittalStatusConstants.Sent,
    };

    private Task<bool> CanViewRates(Guid userId) => jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewRates);

    private async Task<TicketFacts> LoadVisibleTicket(Guid ticketId, string operation)
    {
        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, UserContextService.UserId);
        return await visibility.Apply(TenantContext.Ticket.AsNoTracking())
            .Where(x => x.Id == ticketId)
            .Select(x => new TicketFacts { Id = x.Id, FacilityId = x.Job!.FacilityId })
            .FirstOrDefaultAsync()
            ?? throw new EntityNotFoundException(operation);
    }

    /// <summary>Entities to wire models: contact and sender names, and the rates only when the caller holds ViewRates. Two small queries however many submittals.</summary>
    private async Task<List<SubmittalModel>> ToModels(List<TenantEntity.Submittal> entities, Guid viewerUserId)
    {
        if (entities.Count == 0)
            return [];

        var canViewRates = await CanViewRates(viewerUserId);
        var contactIds = entities.Where(x => x.ClientContactId != null).Select(x => x.ClientContactId!.Value).Distinct().ToList();
        var userIds = entities.Select(x => x.SubmittedByUserId).Distinct().ToList();

        var contacts = contactIds.Count == 0
            ? []
            : (await TenantContext.ClientContact.AsNoTracking()
                    .Where(x => contactIds.Contains(x.Id))
                    .Select(x => new { x.Id, x.FirstName, x.LastName, x.Title })
                    .ToListAsync())
                .ToDictionary(x => x.Id, x => (Name: $"{x.FirstName} {x.LastName}".Trim(), x.Title));
        var users = (await TenantContext.UserAccount.AsNoTracking()
                .Where(x => userIds.Contains(x.UserId))
                .Select(x => new { x.UserId, x.FirstName, x.LastName })
                .ToListAsync())
            .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());

        return entities.Select(x => new SubmittalModel
        {
            Id = x.Id,
            TicketId = x.TicketId,
            ClientContactId = x.ClientContactId,
            ContactName = x.ClientContactId is { } cid && contacts.TryGetValue(cid, out var contact) ? contact.Name : null,
            ContactTitle = x.ClientContactId is { } tid && contacts.TryGetValue(tid, out var titled) ? titled.Title : null,
            SubmittedAt = x.SubmittedAt,
            SubmittedByUserId = x.SubmittedByUserId,
            SubmittedByName = users.GetValueOrDefault(x.SubmittedByUserId),
            Note = x.Note,
            CanViewRates = canViewRates,
            BillRatePresented = canViewRates ? x.BillRatePresented : null,
            PayRatePresented = canViewRates ? x.PayRatePresented : null,
            Status = x.Status,
            ClientRespondedAt = x.ClientRespondedAt,
            ClientResponseNote = x.ClientResponseNote,
        }).ToList();
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private sealed class ListRow
    {
        public Guid Id { get; init; }
        public Guid TicketId { get; init; }
        public Guid CandidateId { get; init; }
        public string CandidateFirst { get; init; } = string.Empty;
        public string CandidateLast { get; init; } = string.Empty;
        public Guid JobId { get; init; }
        public string JobTitle { get; init; } = string.Empty;
        public Guid? FacilityId { get; init; }
        public string? FacilityName { get; init; }
        public Guid? ClientId { get; init; }
        public string? ClientName { get; init; }
        public Guid? ClientContactId { get; init; }
        public string? ContactFirst { get; init; }
        public string? ContactLast { get; init; }
        public DateTime SubmittedAt { get; init; }
        public Guid SubmittedByUserId { get; init; }
        public SubmittalStatusConstants Status { get; init; }
        public DateTime? ClientRespondedAt { get; init; }
        public string? ClientResponseNote { get; init; }
    }

    private sealed class TicketFacts
    {
        public Guid Id { get; set; }
        public Guid? FacilityId { get; set; }
    }
}
