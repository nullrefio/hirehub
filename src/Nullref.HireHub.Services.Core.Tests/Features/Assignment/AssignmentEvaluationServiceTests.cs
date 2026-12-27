using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Assignment;

/// <summary>
/// Chunk 67b: the facility evaluation of a placement and Do Not Return. Today is fixed at 2026-10-20 (two weeks into an assignment that started 2026-10-06). One row per (assignment, source); setting or lifting Do Not Return
/// needs ManageDoNotReturn while a rating, would-rehire or note does not; every change is audited under AssignmentEvaluation.
/// </summary>
public class AssignmentEvaluationServiceTests : BoardSignalsTestBase
{
    private static readonly DateOnly Today = new(2026, 10, 20);
    private static readonly DateOnly Start = new(2026, 10, 6);
    private static readonly DateOnly End = new(2027, 1, 4);

    private sealed class FixedClockEvaluationService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService, IAuditService auditService, DateOnly today)
        : AssignmentEvaluationService(serviceConfiguration, jobAuthorizationService, auditService)
    {
        protected override DateOnly Today() => today;
    }

    private AssignmentEvaluationService Service()
        => GetService<FixedClockEvaluationService>(GetJobAuthorizationService(), GetService<AuditService>(), Today);

    /// <summary>A Hired ticket with an assignment that is Active on <see cref="Today"/> and sits at a facility of a client.</summary>
    private (Guid TicketId, Guid AssignmentId, Guid FacilityId, Guid ClientId, World World) Placement(bool withFacility = true, DateOnly? start = null, DateOnly? end = null, AssignmentStatusConstants? stored = null)
    {
        var world = SeedWorld();
        var ticketId = SeedTicket(world, stageId: world.HiredStageId);
        var assignmentId = SeedAssignment(ticketId, start ?? Start, end ?? End, stored);
        var (clientId, facilityId) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        if (withFacility)
        {
            using var context = OpenTenantContext();
            var assignment = context.Assignment.Single(x => x.Id == assignmentId);
            assignment.FacilityId = facilityId;
            assignment.Facility = "St. Mary's";
            context.SaveChanges();
        }

        return (ticketId, assignmentId, facilityId, clientId, world);
    }

    private int AuditCount(Guid evaluationId, AuditActionConstants action)
    {
        using var context = OpenTenantContext();
        return context.AuditEntry.Count(x => x.SubjectType == AuditSubjectTypeConstants.AssignmentEvaluation && x.SubjectId == evaluationId && x.Action == action);
    }

    private static SaveAssignmentEvaluationModel Rated(int rating = 4, bool? rehire = true, string? note = null)
        => new() { Rating = rating, WouldRehire = rehire, Note = note };

    private static SaveAssignmentEvaluationModel DoNotReturn(DoNotReturnScopeConstants scope = DoNotReturnScopeConstants.Facility, int? rating = 2)
        => new() { Rating = rating, DoNotReturn = true, DoNotReturnScope = scope, Note = "Did not follow unit protocol" };

    /// <summary>Signs in as a recruiter-like user who can see tickets and edit candidates but cannot manage Do Not Return.</summary>
    private Guid SignInAsRecruiter() => SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates, PermissionConstants.ViewKanbanBoard);

    // ---- Save: upsert per source

    [Fact]
    public async Task Save_CreatesTheStaffRow_ThenUpdatesTheSameRow()
    {
        var admin = SignInAsAdmin();
        var (ticketId, assignmentId, _, _, _) = Placement();

        var first = await Service().Save(ticketId, Rated(4, true, "  Great with the team  "));
        var second = await Service().Save(ticketId, Rated(5, true, "Excellent"));

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(assignmentId, first.AssignmentId);
        Assert.Equal(AssignmentEvaluationSourceConstants.Staff, first.Source);
        Assert.Equal("Great with the team", first.Note);
        Assert.Equal(5, second.Rating);
        Assert.Equal(admin, second.RecordedByUserId);
        Assert.Equal("Test Admin", second.RecordedByName);
        Assert.False(second.IsDoNotReturnActive);
        using var context = OpenTenantContext();
        Assert.Single(context.AssignmentEvaluation.Where(x => x.AssignmentId == assignmentId).ToList());
        Assert.Equal(1, AuditCount(first.Id, AuditActionConstants.Create));
        Assert.Equal(1, AuditCount(first.Id, AuditActionConstants.Update));
    }

    [Fact]
    public async Task Save_LeavesAClientContactsRowAlone_AndListShowsBothRows()
    {
        SignInAsAdmin();
        var (ticketId, assignmentId, _, _, _) = Placement();
        Guid contactRowId;
        using (var context = OpenTenantContext())
        {
            var contactRow = new TenantEntity.AssignmentEvaluation
            {
                AssignmentId = assignmentId, Source = AssignmentEvaluationSourceConstants.ClientContact, Rating = 3, WouldRehire = false,
                RecordedByUserId = Guid.NewGuid(), RecordedAt = DateTime.UtcNow,
            };
            context.AssignmentEvaluation.Add(contactRow);
            context.SaveChanges();
            contactRowId = contactRow.Id;
        }

        var staff = await Service().Save(ticketId, Rated(5));

        Assert.NotEqual(contactRowId, staff.Id);
        var list = await Service().ListForTicket(ticketId);
        Assert.Equal(assignmentId, list.AssignmentId);
        Assert.Equal([AssignmentEvaluationSourceConstants.Staff, AssignmentEvaluationSourceConstants.ClientContact], list.Items.Select(x => x.Source).ToList());
        Assert.Equal(3, list.Items.Single(x => x.Id == contactRowId).Rating);
        Assert.Equal(5, list.Items.Single(x => x.Id == staff.Id).Rating);
    }

    // ---- Save: refusals and validation

    [Fact]
    public async Task Save_WithoutAnAssignment_Is422NoAssignment()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticketId = SeedTicket(world, stageId: world.HiredStageId);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Save(ticketId, Rated()));

        Assert.Equal("no_assignment", ex.Code);
    }

    [Fact]
    public async Task Save_ForAScheduledAssignment_Is422NotStarted()
    {
        SignInAsAdmin();
        var (ticketId, _, _, _, _) = Placement(start: new DateOnly(2026, 11, 2), end: new DateOnly(2027, 2, 1));

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Save(ticketId, Rated()));

        Assert.Equal("not_started", ex.Code);
    }

    [Fact]
    public async Task Save_ForACancelledNoShow_IsAllowed()
    {
        SignInAsAdmin();
        var (ticketId, _, _, _, _) = Placement(start: new DateOnly(2026, 11, 2), end: new DateOnly(2027, 2, 1), stored: AssignmentStatusConstants.Cancelled);

        var saved = await Service().Save(ticketId, Rated(1, false, "Did not show"));

        Assert.Equal(1, saved.Rating);
        Assert.False(saved.WouldRehire);
    }

    [Fact]
    public async Task Save_ForATicketTheCallerCannotSee_Is404()
    {
        SignInAsUserWithPermissions(PermissionConstants.EditCandidates);
        var (ticketId, _, _, _, _) = Placement();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().Save(ticketId, Rated()));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().ListForTicket(ticketId));
    }

    [Fact]
    public async Task Save_ChecksTheModel()
    {
        SignInAsAdmin();
        var (ticketId, _, _, _, _) = Placement();

        await Assert.ThrowsAsync<RequestValidationException>(() => Service().Save(ticketId, new SaveAssignmentEvaluationModel { Rating = 0 }));
        await Assert.ThrowsAsync<RequestValidationException>(() => Service().Save(ticketId, new SaveAssignmentEvaluationModel { Rating = 6 }));
        await Assert.ThrowsAsync<RequestValidationException>(() => Service().Save(ticketId, new SaveAssignmentEvaluationModel { Note = new string('x', 1001) }));
        // Nothing to save, and a Do Not Return without a scope.
        await Assert.ThrowsAsync<RequestValidationException>(() => Service().Save(ticketId, new SaveAssignmentEvaluationModel { Note = "   " }));
        await Assert.ThrowsAsync<RequestValidationException>(() => Service().Save(ticketId, new SaveAssignmentEvaluationModel { DoNotReturn = true }));
        using var context = OpenTenantContext();
        Assert.Empty(context.AssignmentEvaluation.ToList());
    }

    [Fact]
    public async Task Save_DoNotReturnWithoutAFacilityRecord_Is422FacilityRequired()
    {
        SignInAsAdmin();
        var (ticketId, _, _, _, _) = Placement(withFacility: false);

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Save(ticketId, DoNotReturn()));

        Assert.Equal("facility_required", ex.Code);
        // A rating alone is fine without a facility.
        Assert.Equal(4, (await Service().Save(ticketId, Rated())).Rating);
    }

    // ---- Do Not Return: permission, history, audit

    [Fact]
    public async Task Save_SettingDoNotReturn_WithoutManageDoNotReturn_Is403_WhileARatingOnlySavePasses()
    {
        SignInAsRecruiter();
        var (ticketId, assignmentId, _, _, _) = Placement();

        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => Service().Save(ticketId, DoNotReturn()));
        var rated = await Service().Save(ticketId, Rated(3));

        Assert.Equal("manage_do_not_return_required", ex.Code);
        Assert.Equal(3, rated.Rating);
        using var context = OpenTenantContext();
        var row = context.AssignmentEvaluation.Single(x => x.AssignmentId == assignmentId);
        Assert.False(row.DoNotReturn);
        Assert.Null(row.DoNotReturnSetAt);
    }

    [Fact]
    public async Task Save_SettingDoNotReturn_StampsTheHistory_AndAuditsTheChange()
    {
        var admin = SignInAsAdmin();
        var (ticketId, _, _, _, _) = Placement();

        var saved = await Service().Save(ticketId, DoNotReturn(DoNotReturnScopeConstants.Client));

        Assert.True(saved.DoNotReturn);
        Assert.True(saved.IsDoNotReturnActive);
        Assert.Equal(DoNotReturnScopeConstants.Client, saved.DoNotReturnScope);
        Assert.Equal(admin, saved.DoNotReturnSetByUserId);
        Assert.Equal("Test Admin", saved.DoNotReturnSetByName);
        Assert.NotNull(saved.DoNotReturnSetAt);
        Assert.Null(saved.DoNotReturnClearedAt);
        // Create for the new row, plus the extra Update entry for the Do Not Return change.
        Assert.Equal(1, AuditCount(saved.Id, AuditActionConstants.Create));
        Assert.Equal(1, AuditCount(saved.Id, AuditActionConstants.Update));
    }

    [Fact]
    public async Task Save_ChangingTheScope_NeedsThePermission_AndRestampsTheSetColumns()
    {
        SignInAsAdmin();
        var (ticketId, _, _, _, _) = Placement();
        var first = await Service().Save(ticketId, DoNotReturn(DoNotReturnScopeConstants.Facility));

        var wider = await Service().Save(ticketId, DoNotReturn(DoNotReturnScopeConstants.Client));

        Assert.Equal(first.Id, wider.Id);
        Assert.Equal(DoNotReturnScopeConstants.Client, wider.DoNotReturnScope);
        Assert.True(wider.DoNotReturnSetAt >= first.DoNotReturnSetAt);
        // Create + set, then update + change.
        Assert.Equal(3, AuditCount(first.Id, AuditActionConstants.Update));

        SignInAsRecruiter();
        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => Service().Save(ticketId, DoNotReturn(DoNotReturnScopeConstants.Facility)));
        Assert.Equal("manage_do_not_return_required", ex.Code);
    }

    [Fact]
    public async Task Save_ByARecruiterWhoResendsTheSameActiveDoNotReturn_Passes_AndKeepsIt()
    {
        SignInAsAdmin();
        var (ticketId, _, _, _, _) = Placement();
        var set = await Service().Save(ticketId, DoNotReturn(DoNotReturnScopeConstants.Facility, rating: 2));
        SignInAsRecruiter();

        var edited = await Service().Save(ticketId, DoNotReturn(DoNotReturnScopeConstants.Facility, rating: 3));

        Assert.Equal(3, edited.Rating);
        Assert.True(edited.IsDoNotReturnActive);
        Assert.Equal(set.DoNotReturnSetAt, edited.DoNotReturnSetAt);
        Assert.Equal(set.DoNotReturnSetByUserId, edited.DoNotReturnSetByUserId);
    }

    [Fact]
    public async Task Save_CannotLiftADoNotReturn_ItNeedsTheClearRouteAndAReason()
    {
        SignInAsAdmin();
        var (ticketId, _, _, _, _) = Placement();
        await Service().Save(ticketId, DoNotReturn());

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().Save(ticketId, Rated(4)));

        Assert.Equal("clear_do_not_return_required", ex.Code);
        Assert.True((await Service().ListForTicket(ticketId)).Items.Single().IsDoNotReturnActive);
    }

    // ---- ClearDoNotReturn

    [Fact]
    public async Task ClearDoNotReturn_StampsTheHistory_KeepsTheScope_AndAudits()
    {
        var admin = SignInAsAdmin();
        var (ticketId, _, _, _, _) = Placement();
        var set = await Service().Save(ticketId, DoNotReturn(DoNotReturnScopeConstants.Client));

        var cleared = await Service().ClearDoNotReturn(ticketId, set.Id, new ClearDoNotReturnModel { Reason = "  Facility reversed its decision  " });

        Assert.False(cleared.DoNotReturn);
        Assert.False(cleared.IsDoNotReturnActive);
        Assert.NotNull(cleared.DoNotReturnClearedAt);
        Assert.Equal(admin, cleared.DoNotReturnClearedByUserId);
        Assert.Equal("Facility reversed its decision", cleared.DoNotReturnClearedReason);
        Assert.Equal(DoNotReturnScopeConstants.Client, cleared.DoNotReturnScope);
        Assert.Equal(set.DoNotReturnSetAt, cleared.DoNotReturnSetAt);
        Assert.Equal(2, AuditCount(set.Id, AuditActionConstants.Update));

        var again = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().ClearDoNotReturn(ticketId, set.Id, new ClearDoNotReturnModel { Reason = "Twice" }));
        Assert.Equal("not_do_not_return", again.Code);
    }

    [Fact]
    public async Task Save_SettingItAgainAfterAClear_RestampsTheSetColumns_AndNullsTheClearedOnes()
    {
        SignInAsAdmin();
        var (ticketId, _, _, _, _) = Placement();
        var set = await Service().Save(ticketId, DoNotReturn());
        await Service().ClearDoNotReturn(ticketId, set.Id, new ClearDoNotReturnModel { Reason = "Mistake" });

        var again = await Service().Save(ticketId, DoNotReturn(DoNotReturnScopeConstants.Facility));

        Assert.Equal(set.Id, again.Id);
        Assert.True(again.IsDoNotReturnActive);
        Assert.Null(again.DoNotReturnClearedAt);
        Assert.Null(again.DoNotReturnClearedByUserId);
        Assert.Null(again.DoNotReturnClearedReason);
        Assert.True(again.DoNotReturnSetAt >= set.DoNotReturnSetAt);
    }

    [Fact]
    public async Task ClearDoNotReturn_WithoutManageDoNotReturn_Is403()
    {
        SignInAsAdmin();
        var (ticketId, _, _, _, _) = Placement();
        var set = await Service().Save(ticketId, DoNotReturn());
        SignInAsRecruiter();

        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => Service().ClearDoNotReturn(ticketId, set.Id, new ClearDoNotReturnModel { Reason = "Because" }));

        Assert.Equal("manage_do_not_return_required", ex.Code);
        using var context = OpenTenantContext();
        Assert.True(context.AssignmentEvaluation.Single(x => x.Id == set.Id).DoNotReturn);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("no")]
    public async Task ClearDoNotReturn_NeedsAReasonOfThreeCharacters(string reason)
    {
        SignInAsAdmin();
        var (ticketId, _, _, _, _) = Placement();
        var set = await Service().Save(ticketId, DoNotReturn());

        await Assert.ThrowsAsync<RequestValidationException>(() => Service().ClearDoNotReturn(ticketId, set.Id, new ClearDoNotReturnModel { Reason = reason }));
        await Assert.ThrowsAsync<RequestValidationException>(() => Service().ClearDoNotReturn(ticketId, set.Id, new ClearDoNotReturnModel { Reason = new string('x', 501) }));
    }

    [Fact]
    public async Task ClearDoNotReturn_ForAnEvaluationOfAnotherTicket_Is404()
    {
        SignInAsAdmin();
        var (ticketId, _, _, _, _) = Placement();
        var (otherTicketId, _, _, _, _) = Placement();
        var set = await Service().Save(ticketId, DoNotReturn());

        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().ClearDoNotReturn(otherTicketId, set.Id, new ClearDoNotReturnModel { Reason = "Wrong ticket" }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().ClearDoNotReturn(ticketId, Guid.NewGuid(), new ClearDoNotReturnModel { Reason = "Unknown id" }));
    }

    // ---- ListForTicket

    [Fact]
    public async Task ListForTicket_WithoutAnAssignment_ReturnsNoItems_AndReportsThePermission()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticketId = SeedTicket(world, stageId: world.HiredStageId);

        var asAdmin = await Service().ListForTicket(ticketId);
        SignInAsRecruiter();
        var asRecruiter = await Service().ListForTicket(ticketId);

        Assert.Null(asAdmin.AssignmentId);
        Assert.Empty(asAdmin.Items);
        Assert.True(asAdmin.CanManageDoNotReturn);
        Assert.False(asRecruiter.CanManageDoNotReturn);
    }

    // ---- GetCandidateSummary

    [Fact]
    public async Task GetCandidateSummary_CountsRatings_AndListsOnlyActiveDoNotReturns()
    {
        SignInAsAdmin();
        var (ticketId, _, facilityId, clientId, world) = Placement();
        await Service().Save(ticketId, DoNotReturn(DoNotReturnScopeConstants.Client, rating: 2));

        // A second placement of the same candidate at another facility: rated 5, would rehire, no DNR. A third that was cleared.
        var secondTicket = SeedTicket(world, stageId: world.HiredStageId, jobId: SeedJob(world));
        SeedAssignment(secondTicket, new DateOnly(2026, 1, 5), new DateOnly(2026, 4, 5));
        await Service().Save(secondTicket, new SaveAssignmentEvaluationModel { Rating = 5, WouldRehire = true });
        var thirdTicket = SeedTicket(world, stageId: world.HiredStageId, jobId: SeedJob(world));
        SeedAssignment(thirdTicket, new DateOnly(2025, 1, 5), new DateOnly(2025, 4, 5));
        using (var context = OpenTenantContext())
        {
            var third = context.Assignment.Single(x => x.TicketId == thirdTicket);
            third.FacilityId = facilityId;
            context.SaveChanges();
        }

        var thirdEvaluation = await Service().Save(thirdTicket, DoNotReturn(DoNotReturnScopeConstants.Facility, rating: 4));
        await Service().ClearDoNotReturn(thirdTicket, thirdEvaluation.Id, new ClearDoNotReturnModel { Reason = "Resolved" });

        var summary = await Service().GetCandidateSummary(world.CandidateId);

        Assert.Equal(3, summary.RatedCount);
        Assert.Equal(3.7m, summary.AverageRating);
        Assert.Equal(1, summary.WouldRehireCount);
        Assert.Equal(0, summary.WouldNotRehireCount);
        var dnr = Assert.Single(summary.DoNotReturns);
        Assert.Equal(ticketId, dnr.TicketId);
        Assert.Equal(DoNotReturnScopeConstants.Client, dnr.Scope);
        Assert.Equal(facilityId, dnr.FacilityId);
        Assert.Equal("St. Mary's", dnr.FacilityName);
        Assert.Equal(clientId, dnr.ClientId);
        Assert.Equal("Mercy Health", dnr.ClientName);
        Assert.Equal("Test Admin", dnr.SetByName);
        Assert.Equal("Did not follow unit protocol", dnr.Note);
    }

    [Fact]
    public async Task GetCandidateSummary_ForACandidateWithNoEvaluations_IsEmpty()
    {
        SignInAsAdmin();
        var world = SeedWorld();

        var summary = await Service().GetCandidateSummary(world.CandidateId);

        Assert.Equal(0, summary.RatedCount);
        Assert.Null(summary.AverageRating);
        Assert.Empty(summary.DoNotReturns);
    }
}
