using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Services;

public interface IAssignmentEvaluationService
{
    /// <summary>The evaluations recorded for the ticket's assignment (none, the staff row, the client contact's row or both) and whether the caller may change Do Not Return. A ticket the caller may not see is a 404; a ticket without an assignment is a 200 with no items.</summary>
    [QueryMethod]
    Task<AssignmentEvaluationsModel> ListForTicket(Guid ticketId);

    /// <summary>Records or changes the staff evaluation (an upsert on the assignment's <c>Staff</c> row). 404 for a ticket the caller may not see, 422 <c>no_assignment</c>, 422 <c>not_started</c> (the assignment is still Scheduled; a cancelled no-show can be evaluated).
    /// Setting or changing Do Not Return needs ManageDoNotReturn tenant-wide (403 <c>manage_do_not_return_required</c>) and an assignment with a facility record (422 <c>facility_required</c>); lifting it goes through <see cref="ClearDoNotReturn"/> (422 <c>clear_do_not_return_required</c>).
    /// A rating, would-rehire or note change needs nothing more than the route's EditCandidates. Audited: Create or Update, plus one more Update entry when Do Not Return was set or changed.</summary>
    [CommandMethod]
    Task<AssignmentEvaluationModel> Save(Guid ticketId, SaveAssignmentEvaluationModel model);

    /// <summary>Lifts an active Do Not Return with a reason (3 to 500 characters): needs ManageDoNotReturn tenant-wide (403 <c>manage_do_not_return_required</c>), 404 for an evaluation that is not on the ticket's assignment, 422 <c>not_do_not_return</c> when none is in force. Audited.</summary>
    [CommandMethod]
    Task<AssignmentEvaluationModel> ClearDoNotReturn(Guid ticketId, Guid evaluationId, ClearDoNotReturnModel model);

    /// <summary>What the facilities said about the candidate, over the candidate's tickets the caller may see: ratings and would-rehire counts, and the active Do Not Returns.</summary>
    [QueryMethod]
    Task<CandidateEvaluationSummaryModel> GetCandidateSummary(Guid candidateId);
}

/// <summary>
/// Facility evaluation of a placement and Do Not Return (Chunk 67b, DATA-INSIGHTS-CHUNK67-SPEC.md). One row per (assignment, source); staff own the <c>Staff</c> row. Everything is keyed by the ticket and goes through <see cref="TicketVisibility"/> like
/// <see cref="AssignmentService"/>. <b>Do Not Return</b> is the sensitive part: setting, changing or clearing it needs the ManageDoNotReturn permission tenant-wide, and every change is audited under
/// <see cref="AuditSubjectTypeConstants.AssignmentEvaluation"/> (the audit has no note column, so who, when and why live on the row). The data is staff-only (spec decision 9). Enforcement reads it through <see cref="DoNotReturnLookup"/>.
/// </summary>
[ScopedLifetime]
public class AssignmentEvaluationService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, IAuditService auditService)
    : ServiceBase(serviceConfiguration), IAssignmentEvaluationService
{
    /// <summary>"Today" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateOnly Today() => AssignmentRules.TodayUtc();

    public async Task<AssignmentEvaluationsModel> ListForTicket(Guid ticketId)
    {
        await RequireVisibleTicket(ticketId, nameof(ListForTicket));
        var canManage = await CanManageDoNotReturn();
        var result = new AssignmentEvaluationsModel { TicketId = ticketId, CanManageDoNotReturn = canManage };

        var assignmentId = await TenantContext.Assignment.AsNoTracking().Where(x => x.TicketId == ticketId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync();
        if (assignmentId == null)
            return result;

        result.AssignmentId = assignmentId;
        var rows = await TenantContext.AssignmentEvaluation.AsNoTracking()
            .Where(x => x.AssignmentId == assignmentId)
            .OrderBy(x => x.Source)
            .ToListAsync();
        result.Items = await ToModels(rows);
        return result;
    }

    public async Task<AssignmentEvaluationModel> Save(Guid ticketId, SaveAssignmentEvaluationModel model)
    {
        model.Validate();
        await RequireVisibleTicket(ticketId, nameof(Save));
        var assignment = await TenantContext.Assignment.AsNoTracking()
            .Where(x => x.TicketId == ticketId)
            .Select(x => new { x.Id, x.StartDate, x.EndDate, x.Status, x.FacilityId })
            .FirstOrDefaultAsync()
            ?? throw new CodedUnprocessableException("no_assignment", "This candidate has no assignment to evaluate yet.");
        if (AssignmentRules.Derive(assignment.StartDate, assignment.EndDate, assignment.Status, Today()) == AssignmentStatusConstants.Scheduled)
            throw new CodedUnprocessableException("not_started", "This assignment has not started yet, so it cannot be evaluated.");

        var entity = await TenantContext.AssignmentEvaluation
            .FirstOrDefaultAsync(x => x.AssignmentId == assignment.Id && x.Source == AssignmentEvaluationSourceConstants.Staff);
        var isNew = entity == null;

        // Do Not Return as stored and as asked for. The scope only counts while the flag is on (it is kept after a clear, for the history).
        var wasActive = entity is { DoNotReturn: true, DoNotReturnClearedAt: null };
        var storedScope = wasActive ? entity!.DoNotReturnScope : null;
        var newScope = model.DoNotReturn ? model.DoNotReturnScope : null;
        var changesDoNotReturn = model.DoNotReturn != wasActive || newScope != storedScope;
        if (changesDoNotReturn)
        {
            if (!await CanManageDoNotReturn())
                throw new CodedForbiddenException("manage_do_not_return_required", "Setting or changing Do Not Return needs the Manage Do Not Return permission.");

            if (wasActive && !model.DoNotReturn)
                throw new CodedUnprocessableException("clear_do_not_return_required", "Lift a Do Not Return with a reason, not by saving the evaluation.");

            if (model.DoNotReturn && assignment.FacilityId == null)
                throw new CodedUnprocessableException("facility_required", "Choose the facility on the assignment before marking Do Not Return.");
        }

        var userId = UserContextService.UserId;
        var now = DateTime.UtcNow;
        entity ??= TenantContext.AssignmentEvaluation.Add(new TenantEntity.AssignmentEvaluation { AssignmentId = assignment.Id, Source = AssignmentEvaluationSourceConstants.Staff }).Entity;
        entity.Rating = model.Rating;
        entity.WouldRehire = model.WouldRehire;
        entity.Note = Clean(model.Note);
        entity.RecordedByUserId = userId;
        entity.RecordedAt = now;
        if (changesDoNotReturn)
        {
            // Setting it (again, or with another scope) re-stamps the set columns and nulls the cleared ones.
            entity.DoNotReturn = true;
            entity.DoNotReturnScope = newScope;
            entity.DoNotReturnSetAt = now;
            entity.DoNotReturnSetByUserId = userId;
            entity.DoNotReturnClearedAt = null;
            entity.DoNotReturnClearedByUserId = null;
            entity.DoNotReturnClearedReason = null;
        }

        await TenantContext.SaveChangesAsync();
        await Audit(entity.Id, isNew ? AuditActionConstants.Create : AuditActionConstants.Update);
        if (changesDoNotReturn)
            await Audit(entity.Id, AuditActionConstants.Update);

        return (await ToModels([entity])).Single();
    }

    public async Task<AssignmentEvaluationModel> ClearDoNotReturn(Guid ticketId, Guid evaluationId, ClearDoNotReturnModel model)
    {
        model.Validate();
        if (!await CanManageDoNotReturn())
            throw new CodedForbiddenException("manage_do_not_return_required", "Lifting a Do Not Return needs the Manage Do Not Return permission.");

        await RequireVisibleTicket(ticketId, nameof(ClearDoNotReturn));
        var entity = await TenantContext.AssignmentEvaluation
            .FirstOrDefaultAsync(x => x.Id == evaluationId && x.Assignment!.TicketId == ticketId)
            ?? throw new EntityNotFoundException(nameof(ClearDoNotReturn));
        if (!entity.DoNotReturn || entity.DoNotReturnClearedAt != null)
            throw new CodedUnprocessableException("not_do_not_return", "There is no Do Not Return to lift.");

        entity.DoNotReturn = false;
        entity.DoNotReturnClearedAt = DateTime.UtcNow;
        entity.DoNotReturnClearedByUserId = UserContextService.UserId;
        entity.DoNotReturnClearedReason = model.Reason.Trim();

        await TenantContext.SaveChangesAsync();
        await Audit(entity.Id, AuditActionConstants.Update);
        return (await ToModels([entity])).Single();
    }

    public async Task<CandidateEvaluationSummaryModel> GetCandidateSummary(Guid candidateId)
    {
        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, UserContextService.UserId);
        var visibleTicketIds = visibility.Apply(TenantContext.Ticket.AsNoTracking()).Where(x => x.CandidateId == candidateId).Select(x => x.Id);

        var rows = await TenantContext.AssignmentEvaluation.AsNoTracking()
            .Where(x => x.Assignment!.CandidateId == candidateId && visibleTicketIds.Contains(x.Assignment.TicketId))
            .Select(x => new
            {
                x.Id, x.AssignmentId, x.Assignment!.TicketId, x.Source, x.Rating, x.WouldRehire, x.DoNotReturn, x.DoNotReturnClearedAt, x.DoNotReturnScope, x.Note,
                x.DoNotReturnSetAt, x.DoNotReturnSetByUserId, x.RecordedAt, x.RecordedByUserId,
                FacilityId = x.Assignment.FacilityId, FacilityName = x.Assignment.ClientFacility != null ? x.Assignment.ClientFacility.Name : x.Assignment.Facility,
                ClientId = x.Assignment.ClientFacility != null ? (Guid?)x.Assignment.ClientFacility.ClientId : null,
                ClientName = x.Assignment.ClientFacility != null && x.Assignment.ClientFacility.Client != null ? x.Assignment.ClientFacility.Client.Name : null,
            })
            .ToListAsync();

        var result = new CandidateEvaluationSummaryModel { CandidateId = candidateId };
        var rated = rows.Where(x => x.Rating != null).ToList();
        result.RatedCount = rated.Count;
        result.AverageRating = rated.Count == 0 ? null : Math.Round((decimal)rated.Average(x => x.Rating!.Value), 1, MidpointRounding.AwayFromZero);
        result.WouldRehireCount = rows.Count(x => x.WouldRehire == true);
        result.WouldNotRehireCount = rows.Count(x => x.WouldRehire == false);

        var active = rows.Where(x => x.DoNotReturn && x.DoNotReturnClearedAt == null && x.DoNotReturnScope != null && x.FacilityId != null).ToList();
        var userIds = active.Select(x => x.DoNotReturnSetByUserId ?? x.RecordedByUserId).Distinct().ToList();
        var names = await UserNames(userIds);
        result.DoNotReturns = active
            .OrderByDescending(x => x.DoNotReturnSetAt ?? x.RecordedAt).ThenBy(x => x.Id)
            .Select(x => new DoNotReturnModel
            {
                EvaluationId = x.Id,
                AssignmentId = x.AssignmentId,
                TicketId = x.TicketId,
                Scope = x.DoNotReturnScope!.Value,
                FacilityId = x.FacilityId!.Value,
                FacilityName = x.FacilityName ?? string.Empty,
                ClientId = x.ClientId,
                ClientName = x.ClientName,
                SetAt = x.DoNotReturnSetAt ?? x.RecordedAt,
                SetByName = names.GetValueOrDefault(x.DoNotReturnSetByUserId ?? x.RecordedByUserId),
                Note = x.Note,
                Source = x.Source,
            })
            .ToList();
        return result;
    }

    private Task Audit(Guid id, AuditActionConstants action)
        => auditService.Log(AuditSubjectTypeConstants.AssignmentEvaluation, id, action, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

    private Task<bool> CanManageDoNotReturn() => jobAuthorizationService.HasTenantWidePermission(UserContextService.UserId, PermissionConstants.ManageDoNotReturn);

    /// <summary>404 unless the ticket exists and the caller may see it (job access, confidential job).</summary>
    private async Task RequireVisibleTicket(Guid ticketId, string operation)
    {
        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, UserContextService.UserId);
        if (!await visibility.Apply(TenantContext.Ticket.AsNoTracking()).AnyAsync(x => x.Id == ticketId))
            throw new EntityNotFoundException(operation);
    }

    private async Task<Dictionary<Guid, string>> UserNames(List<Guid> userIds)
    {
        if (userIds.Count == 0)
            return [];

        return (await TenantContext.UserAccount.AsNoTracking()
                .Where(x => userIds.Contains(x.UserId))
                .Select(x => new { x.UserId, x.FirstName, x.LastName })
                .ToListAsync())
            .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());
    }

    private async Task<List<AssignmentEvaluationModel>> ToModels(List<TenantEntity.AssignmentEvaluation> entities)
    {
        if (entities.Count == 0)
            return [];

        var userIds = entities
            .SelectMany(x => new[] { x.RecordedByUserId, x.DoNotReturnSetByUserId, x.DoNotReturnClearedByUserId })
            .OfType<Guid>().Distinct().ToList();
        var names = await UserNames(userIds);
        var contactIds = entities.Where(x => x.ClientContactId.HasValue).Select(x => x.ClientContactId!.Value).Distinct().ToList();
        var contacts = contactIds.Count == 0
            ? []
            : (await TenantContext.ClientContact.AsNoTracking()
                    .Where(x => contactIds.Contains(x.Id))
                    .Select(x => new { x.Id, x.FirstName, x.LastName })
                    .ToListAsync())
                .ToDictionary(x => x.Id, x => $"{x.FirstName} {x.LastName}".Trim());

        return entities.Select(x => new AssignmentEvaluationModel
        {
            Id = x.Id,
            AssignmentId = x.AssignmentId,
            Source = x.Source,
            Rating = x.Rating,
            WouldRehire = x.WouldRehire,
            DoNotReturn = x.DoNotReturn,
            DoNotReturnScope = x.DoNotReturnScope,
            Note = x.Note,
            RecordedByUserId = x.RecordedByUserId,
            RecordedByName = names.GetValueOrDefault(x.RecordedByUserId),
            RecordedAt = x.RecordedAt,
            ClientContactId = x.ClientContactId,
            ClientContactName = x.ClientContactId is { } contactId ? contacts.GetValueOrDefault(contactId) : null,
            DoNotReturnSetAt = x.DoNotReturnSetAt,
            DoNotReturnSetByUserId = x.DoNotReturnSetByUserId,
            DoNotReturnSetByName = x.DoNotReturnSetByUserId is { } setBy ? names.GetValueOrDefault(setBy) : null,
            DoNotReturnClearedAt = x.DoNotReturnClearedAt,
            DoNotReturnClearedByUserId = x.DoNotReturnClearedByUserId,
            DoNotReturnClearedByName = x.DoNotReturnClearedByUserId is { } clearedBy ? names.GetValueOrDefault(clearedBy) : null,
            DoNotReturnClearedReason = x.DoNotReturnClearedReason,
            IsDoNotReturnActive = x.DoNotReturn && x.DoNotReturnClearedAt == null,
        }).ToList();
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
