using Microsoft.Extensions.Logging;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Client.Utilities;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Services;

public interface IAssignmentService
{
    /// <summary>The ticket's assignment (null when it has none) and, for a Hired ticket without one, what the job suggests for recording it by hand. A ticket the caller may not see (job access, confidential job) is a 404.</summary>
    [QueryMethod]
    Task<TicketAssignmentModel> GetForTicket(Guid ticketId);

    /// <summary>Every assignment of the candidate on tickets the caller may see, newest start first.</summary>
    [QueryMethod]
    Task<ListItemsModel<AssignmentModel>> ListForCandidate(Guid candidateId);

    /// <summary>Records an assignment by hand for a ticket in a Hired-kind stage that has none (the job had no start date or duration). 422 <c>not_hired</c> otherwise, 409 <c>assignment_exists</c> for a second one.
    /// Rates need ViewRates (403 <c>view_rates_required</c>). Audited.</summary>
    [CommandMethod]
    Task<AssignmentModel> Create(Guid ticketId, CreateAssignmentModel model);

    /// <summary>Edits facility, shift, start date, guaranteed hours and (with ViewRates) the rates (the rates now, i.e. those of the latest period: earlier rate changes stay in the extension history). The end date moves only through <see cref="Extend"/> and <see cref="EndEarly"/>. 422 <c>assignment_closed</c> once ended early or cancelled. Audited.</summary>
    [CommandMethod]
    Task<AssignmentModel> Update(Guid ticketId, UpdateAssignmentModel model);

    /// <summary>Moves the end date forward and records the previous and new dates, who and why. 422 <c>extend_not_forward</c> unless the new date is after the current end date; 422 <c>assignment_closed</c> once ended early or cancelled. Audited.</summary>
    [CommandMethod]
    Task<AssignmentModel> Extend(Guid ticketId, ExtendAssignmentModel model);

    /// <summary>Ends a started assignment before its end date: the last day worked becomes the end date, the status Ended early, the reason is kept, with who called it off and a reason from the catalog (both required, Chunk 67a; 422 <c>reason_not_found</c> / <c>reason_inactive</c>). 422 <c>not_started</c> (cancel it instead), <c>already_completed</c>,
    /// <c>invalid_last_day</c> (before the start date) or <c>not_early</c> (not before the current end date). Audited.</summary>
    [CommandMethod]
    Task<AssignmentModel> EndEarly(Guid ticketId, EndAssignmentEarlyModel model);

    /// <summary>Calls off an assignment that has not started: status Cancelled, with who called it off and a reason from the catalog (both required, Chunk 67a; 422 <c>reason_not_found</c> / <c>reason_inactive</c>) and an optional note. 422 <c>already_started</c> (end it early instead) or <c>already_completed</c>. Audited.</summary>
    [CommandMethod]
    Task<AssignmentModel> Cancel(Guid ticketId, CancelAssignmentModel model);

    /// <summary>The CreateAssignment transition effect: creates the ticket's assignment from the job's facility, shift, start date and duration, right after a move into a Hired-kind stage. Returns the new
    /// assignment's id, or null when nothing was created: the ticket already has one (idempotent), or the job has no start date or no positive duration (dates are never invented; staff can record one by hand).
    /// Internal caller only: no permission or visibility check (the move was already allowed), no command.</summary>
    Task<Guid?> CreateFromHire(Guid ticketId);
}

/// <summary>
/// The assignment record behind a Hired ticket (Chunk 54a, PLACEMENT-INSIGHTS-PLAN.md): get, record by hand, edit, extend, end early and cancel, every change audited. Everything is keyed by the ticket (one
/// assignment per ticket) and goes through <see cref="TicketVisibility"/>, so an assignment on a confidential job is a 404 to someone who cannot see the job. Status is derived from the dates on read
/// (<see cref="AssignmentRules"/>). <b>Rates and margin</b> are returned only to a caller who holds ViewRates tenant-wide and accepted only from one; everyone else gets them as null and a write that carries a rate
/// is refused with 403 <c>view_rates_required</c>.
/// </summary>
[ScopedLifetime]
public class AssignmentService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, IAuditService auditService)
    : ServiceBase(serviceConfiguration), IAssignmentService
{
    /// <summary>"Today" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateOnly Today() => AssignmentRules.TodayUtc();

    public async Task<TicketAssignmentModel> GetForTicket(Guid ticketId)
    {
        var ticket = await LoadVisibleTicket(ticketId, nameof(GetForTicket));
        var entity = await TenantContext.Assignment.AsNoTracking()
            .Include(x => x.Extensions)
            .FirstOrDefaultAsync(x => x.TicketId == ticketId);

        var result = new TicketAssignmentModel { TicketId = ticketId };
        if (entity != null)
        {
            result.Assignment = (await ToModels([entity])).Single();
            return result;
        }

        if (ticket.StageKind == StageKindConstants.Hired)
        {
            var dates = AssignmentRules.FromJob(ticket.JobStartDate, ticket.JobDurationWeeks);
            result.CanRecord = true;
            result.Suggestion = new AssignmentSuggestionModel { Facility = ticket.JobFacility, FacilityId = ticket.JobFacilityId, Shift = ticket.JobShift, StartDate = dates?.Start, EndDate = dates?.End };
        }

        return result;
    }

    public async Task<ListItemsModel<AssignmentModel>> ListForCandidate(Guid candidateId)
    {
        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, UserContextService.UserId);
        var visibleTicketIds = visibility.Apply(TenantContext.Ticket.AsNoTracking()).Where(x => x.CandidateId == candidateId).Select(x => x.Id);

        var entities = await TenantContext.Assignment.AsNoTracking()
            .Include(x => x.Extensions)
            .Where(x => x.CandidateId == candidateId && visibleTicketIds.Contains(x.TicketId))
            .OrderByDescending(x => x.StartDate).ThenBy(x => x.Id)
            .ToListAsync();

        return new ListItemsModel<AssignmentModel> { Items = await ToModels(entities) };
    }

    public async Task<AssignmentModel> Create(Guid ticketId, CreateAssignmentModel model)
    {
        model.Validate();
        await RequireRatePermission(model);
        var ticket = await LoadVisibleTicket(ticketId, nameof(Create));
        var facility = await FacilityLookup.RequireUsable(TenantContext, model.FacilityId, null);

        if (ticket.StageKind != StageKindConstants.Hired)
            throw new CodedUnprocessableException("not_hired", "An assignment can only be recorded once the candidate is in a Hired stage.");

        if (await TenantContext.Assignment.AnyAsync(x => x.TicketId == ticketId))
            throw new ConflictException("assignment_exists", "This candidate already has an assignment for this job.");

        var entity = new TenantEntity.Assignment
        {
            TicketId = ticketId,
            CandidateId = ticket.CandidateId,
            JobId = ticket.JobId,
            Facility = facility?.Name ?? Clean(model.Facility),
            FacilityId = facility?.Id,
            Shift = Clean(model.Shift),
            StartDate = model.StartDate,
            EndDate = model.EndDate,
            GuaranteedHoursPerWeek = model.GuaranteedHoursPerWeek,
            PayRate = model.PayRate,
            BillRate = model.BillRate,
            RatePeriod = model.RatePeriod,
        };
        TenantContext.Assignment.Add(entity);
        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.Assignment, entity.Id, AuditActionConstants.Create, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);
        return (await ToModels([entity])).Single();
    }

    public async Task<AssignmentModel> Update(Guid ticketId, UpdateAssignmentModel model)
    {
        model.Validate();
        var canViewRates = await RequireRatePermission(model);
        var entity = await LoadOpenAssignment(ticketId, nameof(Update));

        if (model.StartDate > entity.EndDate)
            throw new CodedUnprocessableException("invalid_dates", "The start date cannot be after the end date. Extend the assignment first.");

        // Full replace: a facility record wins over the text; without one only the text stays.
        var facility = await FacilityLookup.RequireUsable(TenantContext, model.FacilityId, entity.FacilityId);
        entity.Facility = facility?.Name ?? Clean(model.Facility);
        entity.FacilityId = facility?.Id;
        entity.Shift = Clean(model.Shift);
        entity.StartDate = model.StartDate;
        entity.GuaranteedHoursPerWeek = model.GuaranteedHoursPerWeek;

        // A caller without ViewRates never saw the rates, so what they send back (nothing) must not wipe them; with the permission a null clears the value.
        if (canViewRates)
        {
            entity.PayRate = model.PayRate;
            entity.BillRate = model.BillRate;
            entity.RatePeriod = model.RatePeriod;
        }

        await TenantContext.SaveChangesAsync();
        await AuditUpdate(entity);
        return (await ToModels([entity])).Single();
    }

    public async Task<AssignmentModel> Extend(Guid ticketId, ExtendAssignmentModel model)
    {
        model.Validate();
        if (model.HasAnyNewRate() && !await CanViewRates())
            throw new CodedForbiddenException("view_rates_required", "Pay and bill rates need the View Rates permission.");

        var entity = await LoadOpenAssignment(ticketId, nameof(Extend));

        if (model.NewEndDate <= entity.EndDate)
            throw new CodedUnprocessableException("extend_not_forward", $"The new end date must be after the current end date ({entity.EndDate:yyyy-MM-dd}).");

        // Chunk 62a: a rate change at extension. Both rates are stored (before and after) so the history reads on its own; a value equal to the current rate, or nothing, is no change. The new rates apply from the day after the old end date.
        var newPay = model.NewPayRate ?? entity.PayRate;
        var newBill = model.NewBillRate ?? entity.BillRate;
        var changesRate = model.HasAnyNewRate() && (newPay != entity.PayRate || newBill != entity.BillRate);
        if (changesRate && entity.RatePeriod == null)
            throw new CodedUnprocessableException("rate_period_missing", "Record whether the rates are hourly or weekly on the assignment before changing a rate at an extension.");

        var extension = new TenantEntity.AssignmentExtension
        {
            AssignmentId = entity.Id,
            PreviousEndDate = entity.EndDate,
            NewEndDate = model.NewEndDate,
            CreatedByUserId = UserContextService.UserId,
            Note = Clean(model.Note),
        };
        if (changesRate)
        {
            extension.PreviousPayRate = entity.PayRate;
            extension.PreviousBillRate = entity.BillRate;
            extension.NewPayRate = newPay;
            extension.NewBillRate = newBill;
            entity.PayRate = newPay;
            entity.BillRate = newBill;
        }

        TenantContext.AssignmentExtension.Add(extension);
        entity.EndDate = model.NewEndDate;

        await TenantContext.SaveChangesAsync();
        await AuditUpdate(entity);
        return (await ToModels([entity])).Single();
    }

    public async Task<AssignmentModel> EndEarly(Guid ticketId, EndAssignmentEarlyModel model)
    {
        model.Validate();
        var entity = await LoadOpenAssignment(ticketId, nameof(EndEarly));

        switch (AssignmentRules.Derive(entity.StartDate, entity.EndDate, entity.Status, Today()))
        {
            case AssignmentStatusConstants.Scheduled:
                throw new CodedUnprocessableException("not_started", "This assignment has not started yet. Cancel it instead.");
            case AssignmentStatusConstants.Completed:
                throw new CodedUnprocessableException("already_completed", "This assignment has already finished.");
        }

        if (model.LastDay < entity.StartDate)
            throw new CodedUnprocessableException("invalid_last_day", "The last day worked cannot be before the start date.");
        if (model.LastDay >= entity.EndDate)
            throw new CodedUnprocessableException("not_early", $"The last day worked must be before the current end date ({entity.EndDate:yyyy-MM-dd}).");

        await CancellationReasonLookup.RequireActive(TenantContext, model.CancellationReasonId!.Value);

        // Keep what was planned (extensions included): EndDate becomes the last day worked, PlannedEndDate remembers the end it had.
        entity.PlannedEndDate = entity.EndDate;
        entity.EndDate = model.LastDay;
        entity.Status = AssignmentStatusConstants.EndedEarly;
        entity.EndReason = model.Reason.Trim();
        entity.CancelledAt = DateTime.UtcNow;
        entity.CancelledBy = model.CancelledBy;
        entity.CancellationReasonId = model.CancellationReasonId;

        await TenantContext.SaveChangesAsync();
        await AuditUpdate(entity);
        return (await ToModels([entity])).Single();
    }

    public async Task<AssignmentModel> Cancel(Guid ticketId, CancelAssignmentModel model)
    {
        model.Validate();
        var entity = await LoadOpenAssignment(ticketId, nameof(Cancel));

        switch (AssignmentRules.Derive(entity.StartDate, entity.EndDate, entity.Status, Today()))
        {
            case AssignmentStatusConstants.Active:
                throw new CodedUnprocessableException("already_started", "This assignment has started. End it early instead.");
            case AssignmentStatusConstants.Completed:
                throw new CodedUnprocessableException("already_completed", "This assignment has already finished.");
        }

        await CancellationReasonLookup.RequireActive(TenantContext, model.CancellationReasonId!.Value);

        entity.Status = AssignmentStatusConstants.Cancelled;
        entity.EndReason = Clean(model.Reason);
        entity.CancelledAt = DateTime.UtcNow;
        entity.CancelledBy = model.CancelledBy;
        entity.CancellationReasonId = model.CancellationReasonId;

        await TenantContext.SaveChangesAsync();
        await AuditUpdate(entity);
        return (await ToModels([entity])).Single();
    }

    public async Task<Guid?> CreateFromHire(Guid ticketId)
    {
        if (await TenantContext.Assignment.AnyAsync(x => x.TicketId == ticketId))
            return null;

        var ticket = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.Id == ticketId)
            .Select(x => new TicketFacts
            {
                Id = x.Id, CandidateId = x.CandidateId, JobId = x.JobId, StageKind = x.CurrentStage!.Kind,
                JobFacility = x.Job!.Facility, JobFacilityId = x.Job!.FacilityId, JobShift = x.Job!.Shift, JobStartDate = x.Job!.StartDate, JobDurationWeeks = x.Job!.DurationWeeks,
            })
            .FirstOrDefaultAsync();
        if (ticket == null)
            return null;

        var dates = AssignmentRules.FromJob(ticket.JobStartDate, ticket.JobDurationWeeks);
        if (dates == null)
        {
            _logger.LogInformation("No assignment was created for ticket {TicketId}: job {JobId} has no start date or duration. Staff can record one by hand.", ticketId, ticket.JobId);
            return null;
        }

        var entity = new TenantEntity.Assignment
        {
            TicketId = ticketId,
            CandidateId = ticket.CandidateId,
            JobId = ticket.JobId,
            Facility = Clean(ticket.JobFacility),
            FacilityId = ticket.JobFacilityId,
            Shift = Clean(ticket.JobShift),
            StartDate = dates.Value.Start,
            EndDate = dates.Value.End,
        };
        TenantContext.Assignment.Add(entity);
        await TenantContext.SaveChangesAsync();

        await auditService.Log(AuditSubjectTypeConstants.Assignment, entity.Id, AuditActionConstants.Create, DataClassConstants.Recruiting, PurposeCodeConstants.SystemAutomation);
        return entity.Id;
    }

    private Task AuditUpdate(TenantEntity.Assignment entity)
        => auditService.Log(AuditSubjectTypeConstants.Assignment, entity.Id, AuditActionConstants.Update, DataClassConstants.Recruiting, PurposeCodeConstants.RoutineRecruiting);

    /// <summary>True when the caller holds ViewRates tenant-wide. Throws 403 when <paramref name="model"/> carries a rate and the caller does not.</summary>
    private async Task<bool> RequireRatePermission(AssignmentDetailsModel model)
    {
        var canViewRates = await CanViewRates();
        if (!canViewRates && model.HasAnyRate())
            throw new CodedForbiddenException("view_rates_required", "Pay and bill rates need the View Rates permission.");

        return canViewRates;
    }

    private Task<bool> CanViewRates() => jobAuthorizationService.HasTenantWidePermission(UserContextService.UserId, PermissionConstants.ViewRates);

    /// <summary>The tracked assignment (with its extensions) of a ticket the caller may see, refusing one that was ended early or cancelled.</summary>
    private async Task<TenantEntity.Assignment> LoadOpenAssignment(Guid ticketId, string operation)
    {
        await LoadVisibleTicket(ticketId, operation);
        var entity = await TenantContext.Assignment
            .Include(x => x.Extensions)
            .FirstOrDefaultAsync(x => x.TicketId == ticketId)
            ?? throw new EntityNotFoundException(operation);

        if (AssignmentRules.IsClosed(entity.Status))
        {
            var what = entity.Status == AssignmentStatusConstants.Cancelled ? "was cancelled" : "was ended early";
            throw new CodedUnprocessableException("assignment_closed", $"This assignment {what}, so it can no longer be changed.");
        }

        return entity;
    }

    private async Task<TicketFacts> LoadVisibleTicket(Guid ticketId, string operation)
    {
        var visibility = await TicketVisibility.Resolve(jobAuthorizationService, UserContextService.UserId);
        return await visibility.Apply(TenantContext.Ticket.AsNoTracking())
            .Where(x => x.Id == ticketId)
            .Select(x => new TicketFacts
            {
                Id = x.Id, CandidateId = x.CandidateId, JobId = x.JobId, StageKind = x.CurrentStage!.Kind,
                JobFacility = x.Job!.Facility, JobFacilityId = x.Job!.FacilityId, JobShift = x.Job!.Shift, JobStartDate = x.Job!.StartDate, JobDurationWeeks = x.Job!.DurationWeeks,
            })
            .FirstOrDefaultAsync()
            ?? throw new EntityNotFoundException(operation);
    }

    /// <summary>Entities to wire models: derived status, names, history with who recorded it, and the rates and margin only when the caller holds ViewRates. Four small queries however many assignments (a fifth, for the reason names, only when some row has a reason).</summary>
    private async Task<List<AssignmentModel>> ToModels(List<TenantEntity.Assignment> entities)
    {
        if (entities.Count == 0)
            return [];

        var today = Today();
        var candidateIds = entities.Select(x => x.CandidateId).Distinct().ToList();
        var jobIds = entities.Select(x => x.JobId).Distinct().ToList();
        var userIds = entities.SelectMany(x => x.Extensions).Select(x => x.CreatedByUserId).Distinct().ToList();

        var candidates = (await TenantContext.Candidate.AsNoTracking()
                .Where(x => candidateIds.Contains(x.Id))
                .Select(x => new { x.Id, x.FirstName, x.LastName })
                .ToListAsync())
            .ToDictionary(x => x.Id, x => $"{x.FirstName} {x.LastName}".Trim());
        var jobs = (await TenantContext.Job.AsNoTracking()
                .Where(x => jobIds.Contains(x.Id))
                .Select(x => new { x.Id, x.Title })
                .ToListAsync())
            .ToDictionary(x => x.Id, x => x.Title);
        var users = userIds.Count == 0
            ? []
            : (await TenantContext.UserAccount.AsNoTracking()
                    .Where(x => userIds.Contains(x.UserId))
                    .Select(x => new { x.UserId, x.FirstName, x.LastName })
                    .ToListAsync())
                .ToDictionary(x => x.UserId, x => $"{x.FirstName} {x.LastName}".Trim());
        var facilityIds = entities.Where(x => x.FacilityId.HasValue).Select(x => x.FacilityId!.Value).Distinct().ToList();
        var clients = facilityIds.Count == 0
            ? []
            : (await TenantContext.Facility.AsNoTracking()
                    .Where(x => facilityIds.Contains(x.Id))
                    .Select(x => new { x.Id, x.ClientId, ClientName = x.Client!.Name })
                    .ToListAsync())
                .ToDictionary(x => x.Id, x => (x.ClientId, x.ClientName));
        var reasonIds = entities.Where(x => x.CancellationReasonId.HasValue).Select(x => x.CancellationReasonId!.Value).Distinct().ToList();
        var reasons = reasonIds.Count == 0
            ? []
            : (await TenantContext.AssignmentCancellationReason.AsNoTracking()
                    .Where(x => reasonIds.Contains(x.Id))
                    .Select(x => new { x.Id, x.Name })
                    .ToListAsync())
                .ToDictionary(x => x.Id, x => x.Name);
        var canViewRates = await CanViewRates();

        return entities.Select(x =>
        {
            var margin = canViewRates
                ? AssignmentRules.Margin(x.PayRate, x.BillRate, x.RatePeriod, x.GuaranteedHoursPerWeek, x.StartDate, x.EndDate)
                : (PerHour: (decimal?)null, PerAssignment: (decimal?)null);
            var extensions = x.Extensions.OrderBy(e => e.CreatedTimestamp).ThenBy(e => e.NewEndDate).ToList();

            return new AssignmentModel
            {
                Id = x.Id,
                TicketId = x.TicketId,
                CandidateId = x.CandidateId,
                CandidateName = candidates.GetValueOrDefault(x.CandidateId, string.Empty),
                JobId = x.JobId,
                JobTitle = jobs.GetValueOrDefault(x.JobId, string.Empty),
                Facility = x.Facility,
                FacilityId = x.FacilityId,
                ClientId = x.FacilityId.HasValue && clients.TryGetValue(x.FacilityId.Value, out var client) ? client.ClientId : null,
                ClientName = x.FacilityId.HasValue && clients.TryGetValue(x.FacilityId.Value, out var clientForName) ? clientForName.ClientName : null,
                Shift = x.Shift,
                StartDate = x.StartDate,
                EndDate = x.EndDate,
                DurationDays = AssignmentRules.DurationDays(x.StartDate, x.EndDate),
                Status = AssignmentRules.Derive(x.StartDate, x.EndDate, x.Status, today),
                EndReason = x.EndReason,
                PlannedEndDate = x.PlannedEndDate,
                CancelledAt = x.CancelledAt,
                CancelledBy = x.CancelledBy,
                CancellationReasonId = x.CancellationReasonId,
                CancellationReasonName = x.CancellationReasonId is { } reasonId && reasons.TryGetValue(reasonId, out var reasonName) ? reasonName : null,
                GuaranteedHoursPerWeek = x.GuaranteedHoursPerWeek,
                CanViewRates = canViewRates,
                PayRate = canViewRates ? x.PayRate : null,
                BillRate = canViewRates ? x.BillRate : null,
                RatePeriod = canViewRates ? x.RatePeriod : null,
                MarginPerHour = margin.PerHour,
                MarginPerAssignment = margin.PerAssignment,
                ExtensionCount = extensions.Count,
                Extensions = extensions.Select(e => new AssignmentExtensionModel
                {
                    Id = e.Id,
                    PreviousEndDate = e.PreviousEndDate,
                    NewEndDate = e.NewEndDate,
                    CreatedByUserId = e.CreatedByUserId,
                    CreatedByName = users.GetValueOrDefault(e.CreatedByUserId),
                    CreatedAt = e.CreatedTimestamp,
                    Note = e.Note,
                    PreviousPayRate = canViewRates ? e.PreviousPayRate : null,
                    PreviousBillRate = canViewRates ? e.PreviousBillRate : null,
                    NewPayRate = canViewRates ? e.NewPayRate : null,
                    NewBillRate = canViewRates ? e.NewBillRate : null,
                }).ToList(),
                CreatedAt = x.CreatedTimestamp,
                UpdatedAt = x.ModifiedTimestamp,
            };
        }).ToList();
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private sealed class TicketFacts
    {
        public Guid Id { get; init; }
        public Guid CandidateId { get; init; }
        public Guid JobId { get; init; }
        public StageKindConstants StageKind { get; init; }
        public string? JobFacility { get; init; }
        public Guid? JobFacilityId { get; init; }
        public string? JobShift { get; init; }
        public DateTime? JobStartDate { get; init; }
        public int? JobDurationWeeks { get; init; }
    }
}
