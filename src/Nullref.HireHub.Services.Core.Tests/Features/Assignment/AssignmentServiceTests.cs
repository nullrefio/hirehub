using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Assignment;

/// <summary>
/// Chunk 54a: the assignment record. Today is fixed at 2026-10-20 (two weeks into a 13-week assignment that started 2026-10-06) so the status edges are testable. Status is derived on read; the stored
/// value exists only for ended early and cancelled. Rates and margin come back only for a caller who holds ViewRates.
/// </summary>
public class AssignmentServiceTests : BoardSignalsTestBase
{
    private static readonly DateOnly Today = new(2026, 10, 20);
    private static readonly DateOnly Start = new(2026, 10, 6);
    private static readonly DateOnly End = new(2027, 1, 4);

    private sealed class FixedClockAssignmentService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, Nullref.HireHub.Services.Core.Features.Audit.Services.IAuditService auditService, DateOnly today)
        : AssignmentService(serviceConfiguration, jobAuthorizationService, auditService)
    {
        protected override DateOnly Today() => today;
    }

    private AssignmentService Service(DateOnly? today = null)
        => GetService<FixedClockAssignmentService>(GetJobAuthorizationService(), GetService<Nullref.HireHub.Services.Core.Features.Audit.Services.AuditService>(), today ?? Today);

    /// <summary>A world whose job has Cedar Grove's dates and a ticket in the Hired stage.</summary>
    private (World World, Guid TicketId) HiredTicket(bool withJobDates = true)
    {
        var world = SeedWorld();
        if (withJobDates)
        {
            using var context = OpenTenantContext();
            var job = context.Job.Single(x => x.Id == world.JobId);
            job.StartDate = new DateTime(2026, 10, 6);
            job.DurationWeeks = 13;
            job.Facility = "Cedar Grove Medical Center";
            job.Shift = "Nights 7p-7a";
            context.SaveChanges();
        }

        return (world, SeedTicket(world, stageId: world.HiredStageId));
    }

    private async Task<AssignmentModel> Recorded(Guid ticketId, bool rates = false)
    {
        var model = new CreateAssignmentModel { Facility = "Cedar Grove", Shift = "Nights", StartDate = Start, EndDate = End, GuaranteedHoursPerWeek = 36m };
        if (rates)
        {
            model.PayRate = 50m;
            model.BillRate = 70m;
            model.RatePeriod = AssignmentRatePeriodConstants.Hourly;
        }

        return await Service().Create(ticketId, model);
    }

    /// <summary>The id of a catalog reason (created on first use, active unless asked otherwise), for the end and cancel models that now require one (Chunk 67a).</summary>
    private Guid ReasonId(string name = "Census low", bool active = true)
    {
        using var context = OpenTenantContext();
        var existing = context.AssignmentCancellationReason.FirstOrDefault(x => x.Name == name);
        if (existing != null)
            return existing.Id;

        var reason = new Nullref.HireHub.DataStorage.TenantDataContext.Entity.AssignmentCancellationReason { Name = name, DefaultCancelledBy = AssignmentCancelledByConstants.Facility, IsActive = active };
        context.AssignmentCancellationReason.Add(reason);
        context.SaveChanges();
        return reason.Id;
    }

    private int AuditCount(Guid assignmentId, AuditActionConstants action)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count(x => x.SubjectType == AuditSubjectTypeConstants.Assignment && x.SubjectId == assignmentId && x.Action == action);
    }

    // ---- CreateFromHire (the effect)

    [Fact]
    public async Task CreateFromHire_FillsTheAssignmentFromTheJob()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();

        var id = await Service().CreateFromHire(ticketId);

        Assert.NotNull(id);
        var assignment = (await Service().GetForTicket(ticketId)).Assignment!;
        Assert.Equal(id, assignment.Id);
        Assert.Equal(Start, assignment.StartDate);
        Assert.Equal(End, assignment.EndDate);
        Assert.Equal(91, assignment.DurationDays);
        Assert.Equal("Cedar Grove Medical Center", assignment.Facility);
        Assert.Equal("Nights 7p-7a", assignment.Shift);
        Assert.Equal(AssignmentStatusConstants.Active, assignment.Status);
        Assert.Equal(0, assignment.ExtensionCount);
        Assert.Equal(1, AuditCount(id!.Value, AuditActionConstants.Create));
    }

    [Fact]
    public async Task CreateFromHire_IsIdempotentPerTicket()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();

        var first = await Service().CreateFromHire(ticketId);
        var second = await Service().CreateFromHire(ticketId);

        Assert.NotNull(first);
        Assert.Null(second);
        using var context = OpenTenantContext();
        Assert.Single(context.Assignment.Where(x => x.TicketId == ticketId).ToList());
    }

    [Fact]
    public async Task CreateFromHire_ForAJobWithoutADateOrDuration_CreatesNothing_AndOffersASuggestionToRecordByHand()
    {
        SignInAsAdmin();
        var (world, ticketId) = HiredTicket(withJobDates: false);
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == world.JobId).Facility = "Cedar Grove Medical Center";
            context.SaveChanges();
        }

        Assert.Null(await Service().CreateFromHire(ticketId));

        var result = await Service().GetForTicket(ticketId);
        Assert.Null(result.Assignment);
        Assert.True(result.CanRecord);
        Assert.Equal("Cedar Grove Medical Center", result.Suggestion!.Facility);
        Assert.Null(result.Suggestion.StartDate);
        Assert.Null(result.Suggestion.EndDate);
        using var check = OpenTenantContext();
        Assert.Empty(check.Assignment.ToList());
    }

    [Fact]
    public async Task GetForTicket_ForATicketThatIsNotHired_HasNothingToRecord()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticketId = SeedTicket(world);

        var result = await Service().GetForTicket(ticketId);

        Assert.Null(result.Assignment);
        Assert.False(result.CanRecord);
        Assert.Null(result.Suggestion);
    }

    // ---- recording by hand

    [Fact]
    public async Task Create_RecordsAnAssignmentForAHiredTicket_AndAuditsIt()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket(withJobDates: false);

        var assignment = await Recorded(ticketId);

        Assert.Equal(ticketId, assignment.TicketId);
        Assert.Equal(AssignmentStatusConstants.Active, assignment.Status);
        Assert.Equal(1, AuditCount(assignment.Id, AuditActionConstants.Create));
    }

    [Fact]
    public async Task Create_ForATicketThatIsNotHired_Is422NotHired()
    {
        SignInAsAdmin();
        var ticketId = SeedTicket(SeedWorld());

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Recorded(ticketId));

        Assert.Equal("not_hired", ex.Code);
    }

    [Fact]
    public async Task Create_WhenOneExists_Is409()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);

        var ex = await Assert.ThrowsAsync<ConflictException>(() => Recorded(ticketId));

        Assert.Equal("assignment_exists", ex.Code);
    }

    [Fact]
    public async Task Create_WithAnEndDateThatIsNotAfterTheStart_IsRefused()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket(withJobDates: false);

        await Assert.ThrowsAnyAsync<Exception>(() => Service().Create(ticketId, new CreateAssignmentModel { StartDate = End, EndDate = Start }));

        using var context = OpenTenantContext();
        Assert.Empty(context.Assignment.ToList());
    }

    [Fact]
    public async Task Create_ForATicketTheCallerCannotSee_IsNotFound()
    {
        var world = SeedWorld(confidentialJob: true);
        var ticketId = SeedTicket(world, stageId: world.HiredStageId);
        SignInAsUserWithPermissions(PermissionConstants.EditCandidates, PermissionConstants.ViewCandidates);

        await Assert.ThrowsAsync<Nullref.Common.ModelBases.Exceptions.EntityNotFoundException>(() => Recorded(ticketId));
    }

    // ---- extend

    [Fact]
    public async Task Extend_MovesTheEndForward_AndKeepsTheHistory()
    {
        var admin = SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);

        var first = await Service().Extend(ticketId, new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 2, 1), Note = "Unit asked for four more weeks" });
        var second = await Service().Extend(ticketId, new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 3, 1) });

        Assert.Equal(new DateOnly(2027, 3, 1), second.EndDate);
        Assert.Equal(2, second.ExtensionCount);
        var history = second.Extensions;
        Assert.Equal(End, history[0].PreviousEndDate);
        Assert.Equal(new DateOnly(2027, 2, 1), history[0].NewEndDate);
        Assert.Equal("Unit asked for four more weeks", history[0].Note);
        Assert.Equal(new DateOnly(2027, 2, 1), history[1].PreviousEndDate);
        Assert.Equal(admin, history[0].CreatedByUserId);
        Assert.Equal("Test Admin", history[0].CreatedByName);
        Assert.Equal(1, first.ExtensionCount);
        Assert.Equal(2, AuditCount(second.Id, AuditActionConstants.Update));
    }

    [Theory]
    [InlineData("2027-01-04")]   // the same end date
    [InlineData("2027-01-03")]   // earlier
    public async Task Extend_ToTheSameOrAnEarlierDate_Is422_AndWritesNoHistory(string newEnd)
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Extend(ticketId, new ExtendAssignmentModel { NewEndDate = DateOnly.Parse(newEnd) }));

        Assert.Equal("extend_not_forward", ex.Code);
        using var context = OpenTenantContext();
        Assert.Empty(context.AssignmentExtension.ToList());
    }

    [Fact]
    public async Task Extend_AnAssignmentThatWasEndedEarly_Is422Closed()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);
        await Service().EndEarly(ticketId, new EndAssignmentEarlyModel { CancelledBy = AssignmentCancelledByConstants.Facility, CancellationReasonId = ReasonId(), LastDay = new DateOnly(2026, 11, 20), Reason = "Census dropped" });

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Extend(ticketId, new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 3, 1) }));

        Assert.Equal("assignment_closed", ex.Code);
    }

    // ---- end early and cancel

    [Fact]
    public async Task EndEarly_SetsTheLastDayAndTheReason_AndTheStatusIsEndedEarly()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);
        DateOnly plannedEnd;
        using (var before = OpenTenantContext())
            plannedEnd = before.Assignment.Single().EndDate;

        var ended = await Service().EndEarly(ticketId, new EndAssignmentEarlyModel { CancelledBy = AssignmentCancelledByConstants.Facility, CancellationReasonId = ReasonId(), LastDay = new DateOnly(2026, 11, 20), Reason = "  Facility census dropped " });

        Assert.Equal(AssignmentStatusConstants.EndedEarly, ended.Status);
        Assert.Equal(new DateOnly(2026, 11, 20), ended.EndDate);
        Assert.Equal("Facility census dropped", ended.EndReason);
        Assert.Equal(plannedEnd, ended.PlannedEndDate);
        using var context = OpenTenantContext();
        Assert.Equal(AssignmentStatusConstants.EndedEarly, context.Assignment.Single().Status);
        Assert.Equal(plannedEnd, context.Assignment.Single().PlannedEndDate);
    }

    [Fact]
    public async Task EndEarly_AfterAnExtension_KeepsTheExtendedEndAsThePlannedEnd()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);
        var extended = await Service().Extend(ticketId, new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 2, 1) });

        var ended = await Service().EndEarly(ticketId, new EndAssignmentEarlyModel { CancelledBy = AssignmentCancelledByConstants.Facility, CancellationReasonId = ReasonId(), LastDay = new DateOnly(2026, 11, 20), Reason = "Facility census dropped" });

        Assert.Equal(extended.EndDate, ended.PlannedEndDate);
        Assert.Equal(new DateOnly(2027, 2, 1), ended.PlannedEndDate);
        Assert.Equal(new DateOnly(2026, 11, 20), ended.EndDate);
    }

    [Fact]
    public async Task AnAssignmentThatWasNotEndedEarly_HasNoPlannedEnd()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);

        var assignment = await Service().GetForTicket(ticketId);

        Assert.Null(assignment.Assignment!.PlannedEndDate);
    }

    [Theory]
    [InlineData("2027-01-04", "not_early")]       // the planned last day is not early
    [InlineData("2026-10-05", "invalid_last_day")] // before it started
    public async Task EndEarly_WithAnInvalidLastDay_Is422(string lastDay, string code)
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().EndEarly(ticketId, new EndAssignmentEarlyModel { CancelledBy = AssignmentCancelledByConstants.Facility, CancellationReasonId = ReasonId(), LastDay = DateOnly.Parse(lastDay), Reason = "Because" }));

        Assert.Equal(code, ex.Code);
    }

    [Fact]
    public async Task EndEarly_BeforeItStarts_Is422NotStarted_AndAfterItEnded_Is422AlreadyCompleted()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);

        var early = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service(new DateOnly(2026, 10, 5)).EndEarly(ticketId, new EndAssignmentEarlyModel { CancelledBy = AssignmentCancelledByConstants.Facility, CancellationReasonId = ReasonId(), LastDay = new DateOnly(2026, 10, 10), Reason = "Because" }));
        var late = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service(new DateOnly(2027, 1, 5)).EndEarly(ticketId, new EndAssignmentEarlyModel { CancelledBy = AssignmentCancelledByConstants.Facility, CancellationReasonId = ReasonId(), LastDay = new DateOnly(2026, 12, 10), Reason = "Because" }));

        Assert.Equal("not_started", early.Code);
        Assert.Equal("already_completed", late.Code);
    }

    [Fact]
    public async Task Cancel_OnlyWhileScheduled()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);

        var started = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Cancel(ticketId, new CancelAssignmentModel { CancelledBy = AssignmentCancelledByConstants.Clinician, CancellationReasonId = ReasonId() }));
        var cancelled = await Service(new DateOnly(2026, 10, 5)).Cancel(ticketId, new CancelAssignmentModel { CancelledBy = AssignmentCancelledByConstants.Clinician, CancellationReasonId = ReasonId(), Reason = "Candidate withdrew" });

        Assert.Equal("already_started", started.Code);
        Assert.Equal(AssignmentStatusConstants.Cancelled, cancelled.Status);
        Assert.Equal("Candidate withdrew", cancelled.EndReason);
        Assert.Null(cancelled.PlannedEndDate);
        var again = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service(new DateOnly(2026, 10, 5)).Cancel(ticketId, new CancelAssignmentModel { CancelledBy = AssignmentCancelledByConstants.Clinician, CancellationReasonId = ReasonId() }));
        Assert.Equal("assignment_closed", again.Code);
    }

    // ---- Chunk 67a: who called it off, and why

    [Fact]
    public async Task Cancel_StoresWhenWhoAndWhy_AndTheModelNamesTheReason()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);
        var reasonId = ReasonId("Found another job");
        var before = DateTime.UtcNow.AddMinutes(-1);

        var cancelled = await Service(new DateOnly(2026, 10, 5)).Cancel(ticketId, new CancelAssignmentModel { CancelledBy = AssignmentCancelledByConstants.Clinician, CancellationReasonId = reasonId });

        Assert.Equal(AssignmentCancelledByConstants.Clinician, cancelled.CancelledBy);
        Assert.Equal(reasonId, cancelled.CancellationReasonId);
        Assert.Equal("Found another job", cancelled.CancellationReasonName);
        Assert.True(cancelled.CancelledAt > before);
        using var context = OpenTenantContext();
        var stored = context.Assignment.Single();
        Assert.Equal((AssignmentCancelledByConstants.Clinician, reasonId), (stored.CancelledBy, stored.CancellationReasonId));
        Assert.NotNull(stored.CancelledAt);
    }

    [Fact]
    public async Task EndEarly_StoresWhenWhoAndWhy_ToTheSameColumnsAsCancel()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);
        var reasonId = ReasonId("Terminated for cause");

        var ended = await Service().EndEarly(ticketId, new EndAssignmentEarlyModel
        {
            LastDay = new DateOnly(2026, 11, 20), Reason = "Left the unit unattended",
            CancelledBy = AssignmentCancelledByConstants.Facility, CancellationReasonId = reasonId,
        });

        Assert.Equal(AssignmentCancelledByConstants.Facility, ended.CancelledBy);
        Assert.Equal("Terminated for cause", ended.CancellationReasonName);
        Assert.NotNull(ended.CancelledAt);
        Assert.Equal("Left the unit unattended", ended.EndReason);
        using var context = OpenTenantContext();
        Assert.Equal(reasonId, context.Assignment.Single().CancellationReasonId);
    }

    [Fact]
    public async Task CancelAndEndEarly_WithoutWhoOrReason_AreValidationErrors_AndChangeNothing()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);

        var noWho = await Assert.ThrowsAsync<RequestValidationException>(() => Service(new DateOnly(2026, 10, 5)).Cancel(ticketId, new CancelAssignmentModel { CancellationReasonId = ReasonId() }));
        var noReason = await Assert.ThrowsAsync<RequestValidationException>(() => Service(new DateOnly(2026, 10, 5)).Cancel(ticketId, new CancelAssignmentModel { CancelledBy = AssignmentCancelledByConstants.Agency }));
        var endNoWho = await Assert.ThrowsAsync<RequestValidationException>(() => Service().EndEarly(ticketId, new EndAssignmentEarlyModel { LastDay = new DateOnly(2026, 11, 20), Reason = "Because", CancellationReasonId = ReasonId() }));
        var endNoReason = await Assert.ThrowsAsync<RequestValidationException>(() => Service().EndEarly(ticketId, new EndAssignmentEarlyModel { LastDay = new DateOnly(2026, 11, 20), Reason = "Because", CancelledBy = AssignmentCancelledByConstants.Agency }));

        static string[] Messages(RequestValidationException ex) => ex.Errors.SelectMany(x => x.Value).Select(x => x.Message).ToArray();
        Assert.Equal(["Say who called it off."], Messages(noWho));
        Assert.Equal(["Pick a reason."], Messages(noReason));
        Assert.Equal(["Say who called it off."], Messages(endNoWho));
        Assert.Equal(["Pick a reason."], Messages(endNoReason));
        Assert.True(noWho.Errors.ContainsKey(nameof(CancelAssignmentModel.CancelledBy)));
        Assert.True(noReason.Errors.ContainsKey(nameof(CancelAssignmentModel.CancellationReasonId)));
        using var context = OpenTenantContext();
        var stored = context.Assignment.Single();
        Assert.Null(stored.Status);
        Assert.Null(stored.CancelledAt);
    }

    [Fact]
    public async Task CancelAndEndEarly_WithAnUnknownOrRetiredReason_Is422()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);
        var retired = ReasonId("Retired one", active: false);

        var unknown = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service(new DateOnly(2026, 10, 5)).Cancel(ticketId, new CancelAssignmentModel { CancelledBy = AssignmentCancelledByConstants.Agency, CancellationReasonId = Guid.NewGuid() }));
        var inactive = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().EndEarly(ticketId, new EndAssignmentEarlyModel { LastDay = new DateOnly(2026, 11, 20), Reason = "Because", CancelledBy = AssignmentCancelledByConstants.Agency, CancellationReasonId = retired }));

        Assert.Equal("reason_not_found", unknown.Code);
        Assert.Equal("reason_inactive", inactive.Code);
        using var context = OpenTenantContext();
        Assert.Null(context.Assignment.Single().Status);
    }

    [Fact]
    public async Task ARowFromBeforeTheChunk_MapsToNulls()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);
        using (var context = OpenTenantContext())
        {
            var row = context.Assignment.Single();
            row.Status = AssignmentStatusConstants.EndedEarly;
            row.EndDate = new DateOnly(2026, 11, 20);
            row.EndReason = "Old reason in words";
            context.SaveChanges();
        }

        var model = (await Service().GetForTicket(ticketId)).Assignment!;

        Assert.Equal(AssignmentStatusConstants.EndedEarly, model.Status);
        Assert.Null(model.CancelledAt);
        Assert.Null(model.CancelledBy);
        Assert.Null(model.CancellationReasonId);
        Assert.Null(model.CancellationReasonName);
    }

    // ---- status on read

    [Theory]
    [InlineData("2026-10-05", AssignmentStatusConstants.Scheduled)]
    [InlineData("2026-10-06", AssignmentStatusConstants.Active)]
    [InlineData("2027-01-04", AssignmentStatusConstants.Active)]
    [InlineData("2027-01-05", AssignmentStatusConstants.Completed)]
    public async Task GetForTicket_DerivesTheStatusFromTheDates(string today, AssignmentStatusConstants expected)
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);

        var result = await Service(DateOnly.Parse(today)).GetForTicket(ticketId);

        Assert.Equal(expected, result.Assignment!.Status);
        using var context = OpenTenantContext();
        Assert.Null(context.Assignment.Single().Status);   // nothing is stored for the derived ones
    }

    // ---- update

    [Fact]
    public async Task Update_ChangesTheDetails_ButNotTheEnd()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);

        var updated = await Service().Update(ticketId, new UpdateAssignmentModel { Facility = "North Wing", Shift = "Days", StartDate = new DateOnly(2026, 10, 8), GuaranteedHoursPerWeek = 40m });

        Assert.Equal("North Wing", updated.Facility);
        Assert.Equal(new DateOnly(2026, 10, 8), updated.StartDate);
        Assert.Equal(End, updated.EndDate);
        Assert.Equal(1, AuditCount(updated.Id, AuditActionConstants.Update));
    }

    [Fact]
    public async Task Update_WithAStartAfterTheEnd_Is422()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket();
        await Service().CreateFromHire(ticketId);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Update(ticketId, new UpdateAssignmentModel { StartDate = End.AddDays(1) }));

        Assert.Equal("invalid_dates", ex.Code);
    }

    // ---- rates

    [Fact]
    public async Task Rates_AreReturnedWithMargin_ToACallerWithViewRates()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket(withJobDates: false);

        var assignment = await Recorded(ticketId, rates: true);

        Assert.True(assignment.CanViewRates);
        Assert.Equal(50m, assignment.PayRate);
        Assert.Equal(70m, assignment.BillRate);
        Assert.Equal(AssignmentRatePeriodConstants.Hourly, assignment.RatePeriod);
        Assert.Equal(20m, assignment.MarginPerHour);
        Assert.Equal(9360m, assignment.MarginPerAssignment);
    }

    [Fact]
    public async Task Rates_AreStrippedServerSide_ForACallerWithoutViewRates_OnEveryRead()
    {
        SignInAsAdmin();
        var (world, ticketId) = HiredTicket(withJobDates: false);
        await Recorded(ticketId, rates: true);
        var candidateId = world.CandidateId;
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates, PermissionConstants.ViewKanbanBoard);

        var single = (await Service().GetForTicket(ticketId)).Assignment!;
        var listed = Assert.Single((await Service().ListForCandidate(candidateId)).Items);

        foreach (var assignment in new[] { single, listed })
        {
            Assert.False(assignment.CanViewRates);
            Assert.Null(assignment.PayRate);
            Assert.Null(assignment.BillRate);
            Assert.Null(assignment.RatePeriod);
            Assert.Null(assignment.MarginPerHour);
            Assert.Null(assignment.MarginPerAssignment);
        }
    }

    [Fact]
    public async Task AWriteThatCarriesARate_FromACallerWithoutViewRates_Is403_AndWritesNothing()
    {
        var (_, ticketId) = HiredTicket(withJobDates: false);
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates, PermissionConstants.ViewKanbanBoard);

        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => Recorded(ticketId, rates: true));

        Assert.Equal("view_rates_required", ex.Code);
        using var context = OpenTenantContext();
        Assert.Empty(context.Assignment.ToList());
    }

    [Fact]
    public async Task AnUpdateFromACallerWithoutViewRates_LeavesTheRatesAsTheyWere()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket(withJobDates: false);
        await Recorded(ticketId, rates: true);
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates, PermissionConstants.ViewKanbanBoard);

        await Service().Update(ticketId, new UpdateAssignmentModel { Facility = "North Wing", StartDate = Start, GuaranteedHoursPerWeek = 36m });

        using var context = OpenTenantContext();
        var entity = context.Assignment.Single();
        Assert.Equal("North Wing", entity.Facility);
        Assert.Equal(50m, entity.PayRate);
        Assert.Equal(70m, entity.BillRate);
        Assert.Equal(AssignmentRatePeriodConstants.Hourly, entity.RatePeriod);
    }

    [Fact]
    public async Task AnUpdateWithoutRates_FromACallerWithViewRates_ClearsThem()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket(withJobDates: false);
        await Recorded(ticketId, rates: true);

        var updated = await Service().Update(ticketId, new UpdateAssignmentModel { StartDate = Start });

        Assert.Null(updated.PayRate);
        Assert.Null(updated.MarginPerHour);
    }

    [Fact]
    public async Task ARateWithoutAPeriod_IsRefused()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket(withJobDates: false);

        await Assert.ThrowsAnyAsync<Exception>(() => Service().Create(ticketId, new CreateAssignmentModel { StartDate = Start, EndDate = End, PayRate = 50m }));
    }

    // ---- Chunk 62a: a rate change at extension

    [Fact]
    public async Task Extend_WithNewRates_StoresBeforeAndAfter_AndMovesTheCurrentRates()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket(withJobDates: false);
        await Recorded(ticketId, rates: true);   // 50 pay / 70 bill, hourly

        var extended = await Service().Extend(ticketId, new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 2, 1), NewPayRate = 55m, NewBillRate = 80m });

        var extension = Assert.Single(extended.Extensions);
        Assert.Equal((50m, 70m, 55m, 80m), (extension.PreviousPayRate, extension.PreviousBillRate, extension.NewPayRate, extension.NewBillRate));
        Assert.Equal((55m, 80m), (extended.PayRate, extended.BillRate));
        using var context = OpenTenantContext();
        var row = context.AssignmentExtension.Single();
        Assert.Equal((50m, 70m, 55m, 80m), (row.PreviousPayRate, row.PreviousBillRate, row.NewPayRate, row.NewBillRate));
    }

    [Fact]
    public async Task Extend_WithOnlyANewBillRate_KeepsThePayRate_AndStoresBothSides()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket(withJobDates: false);
        await Recorded(ticketId, rates: true);

        var extended = await Service().Extend(ticketId, new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 2, 1), NewBillRate = 75m });

        var extension = Assert.Single(extended.Extensions);
        Assert.Equal((50m, 70m, 50m, 75m), (extension.PreviousPayRate, extension.PreviousBillRate, extension.NewPayRate, extension.NewBillRate));
        Assert.Equal((50m, 75m), (extended.PayRate, extended.BillRate));
    }

    [Fact]
    public async Task Extend_WithRatesEqualToTheCurrentOnes_OrNone_IsNoRateChange()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket(withJobDates: false);
        await Recorded(ticketId, rates: true);

        await Service().Extend(ticketId, new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 2, 1), NewPayRate = 50m, NewBillRate = 70m });
        await Service().Extend(ticketId, new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 3, 1) });

        using var context = OpenTenantContext();
        Assert.All(context.AssignmentExtension.ToList(), x => Assert.Equal((null, null, null, null), (x.PreviousPayRate, x.PreviousBillRate, x.NewPayRate, x.NewBillRate)));
    }

    [Fact]
    public async Task Extend_WithANewRate_FromACallerWithoutViewRates_Is403_AndExtendsNothing()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket(withJobDates: false);
        await Recorded(ticketId, rates: true);
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates, PermissionConstants.ViewKanbanBoard);

        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => Service().Extend(ticketId, new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 2, 1), NewBillRate = 99m }));

        Assert.Equal("view_rates_required", ex.Code);
        using var context = OpenTenantContext();
        Assert.Empty(context.AssignmentExtension.ToList());
        Assert.Equal(70m, context.Assignment.Single().BillRate);

        // The same caller can still extend without touching a rate.
        var extended = await Service().Extend(ticketId, new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 2, 1) });
        Assert.Equal(1, extended.ExtensionCount);
    }

    [Fact]
    public async Task TheRatesOfAnExtension_AreReturnedOnlyToACallerWithViewRates()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket(withJobDates: false);
        await Recorded(ticketId, rates: true);
        await Service().Extend(ticketId, new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 2, 1), NewPayRate = 55m, NewBillRate = 80m });
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates, PermissionConstants.ViewKanbanBoard);

        var assignment = (await Service().GetForTicket(ticketId)).Assignment!;

        var extension = Assert.Single(assignment.Extensions);
        Assert.Equal((null, null, null, null), (extension.PreviousPayRate, extension.PreviousBillRate, extension.NewPayRate, extension.NewBillRate));
        Assert.DoesNotContain("\"NewPayRate\":55", System.Text.Json.JsonSerializer.Serialize(assignment));
        Assert.DoesNotContain("\"NewBillRate\":80", System.Text.Json.JsonSerializer.Serialize(assignment));
    }

    [Fact]
    public async Task Extend_WithANewRate_OnAnAssignmentWithoutARatePeriod_Is422()
    {
        SignInAsAdmin();
        var (_, ticketId) = HiredTicket(withJobDates: false);
        await Recorded(ticketId, rates: false);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Extend(ticketId, new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 2, 1), NewBillRate = 80m }));

        Assert.Equal("rate_period_missing", ex.Code);
        using var context = OpenTenantContext();
        Assert.Empty(context.AssignmentExtension.ToList());
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(null, 100001)]
    public void AnExtensionRateOutOfRange_FailsValidation(int? pay, int? bill)
    {
        var model = new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 2, 1), NewPayRate = pay, NewBillRate = bill };

        Assert.NotEmpty(model.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(model)));
    }

    // ---- visibility

    [Fact]
    public async Task ListForCandidate_LeavesOutAssignmentsOnJobsTheCallerCannotSee()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var hidden = SeedJob(world, confidential: true, title: "Confidential");
        var visibleTicket = SeedTicket(world, stageId: world.HiredStageId);
        var hiddenTicket = SeedTicket(world, stageId: world.HiredStageId, jobId: hidden);
        SeedAssignment(visibleTicket, Start, End);
        SeedAssignment(hiddenTicket, Start, End);
        var candidate = world.CandidateId;

        Assert.Equal(2, (await Service().ListForCandidate(candidate)).Items.Count);

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);
        var seen = Assert.Single((await Service().ListForCandidate(candidate)).Items);
        Assert.Equal(visibleTicket, seen.TicketId);
        await Assert.ThrowsAsync<Nullref.Common.ModelBases.Exceptions.EntityNotFoundException>(() => Service().GetForTicket(hiddenTicket));
    }
}
