using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 67a: the fall-off report over a real (in-memory) tenant. Today is fixed at 2026-09-30 (the board-signals clock). The arithmetic is in <see cref="FallOffRulesTests"/>; this covers the query: which assignments are read, who is credited, and who may see what.</summary>
public class PlacementOutcomesServiceTests : BoardSignalsTestBase
{
    private static readonly DateOnly Today = new(2026, 9, 30);
    private int _placed;

    private sealed class FixedClockPlacementOutcomesService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService)
        : PlacementOutcomesService(serviceConfiguration, jobAuthorizationService)
    {
        protected override DateOnly Today() => new(2026, 9, 30);
    }

    private PlacementOutcomesService Service() => GetService<FixedClockPlacementOutcomesService>(GetJobAuthorizationService());

    private Task<Nullref.HireHub.Services.Core.Features.Analytics.Models.FallOffReportModel> Report(string? groupBy = null, int daysBack = 60)
        => Service().GetFallOffs(Today.AddDays(-daysBack), Today, groupBy);

    /// <summary>A person on a Hired ticket with an assignment starting <paramref name="startOffset"/> days from today; a fall-off carries who and why when given.</summary>
    private Guid Place(World world, int startOffset, AssignmentStatusConstants? status = null, AssignmentCancelledByConstants? by = null, string? reason = null, Guid? jobId = null, Guid? facilityId = null)
    {
        var candidate = SeedCandidate($"P{++_placed:000}", "Nurse");
        var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: candidate, jobId: jobId);
        var assignment = SeedAssignment(ticket, Today.AddDays(startOffset), Today.AddDays(startOffset + 90), status);
        using var context = OpenTenantContext();
        var row = context.Assignment.Single(x => x.Id == assignment);
        row.FacilityId = facilityId;
        if (by != null || reason != null)
        {
            row.CancelledAt = Now;
            row.CancelledBy = by;
            row.CancellationReasonId = reason == null ? null : context.AssignmentCancellationReason.Single(x => x.Name == reason).Id; // the seven defaults every tenant is seeded with
        }

        context.SaveChanges();
        return assignment;
    }

    private void PlaceMany(World world, int count, int startOffset = -30, Guid? jobId = null, Guid? facilityId = null)
    {
        for (var i = 0; i < count; i++)
            Place(world, startOffset, jobId: jobId, facilityId: facilityId);
    }

    [Fact]
    public async Task TheReport_CountsWhatWasDueToStart_AndSplitsTheFallOffsByWhoAndWhy()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        PlaceMany(world, 3);
        Place(world, -20, AssignmentStatusConstants.Cancelled, AssignmentCancelledByConstants.Facility, "Census low");
        Place(world, -15, AssignmentStatusConstants.Cancelled, AssignmentCancelledByConstants.Agency, "Failed compliance");
        Place(world, -10, AssignmentStatusConstants.EndedEarly, AssignmentCancelledByConstants.Clinician, "Found another job");
        Place(world, 10); // starts in the future: not due yet
        Place(world, 12, AssignmentStatusConstants.Cancelled, AssignmentCancelledByConstants.Clinician, "Did not show"); // cancelled before its planned start has even come: not due either

        var report = await Report();

        Assert.False(report.IsSuppressed);
        Assert.Equal(6, report.DueToStart);
        Assert.Equal((3, 2, 1), (report.FallOffs, report.BeforeStart, report.AfterStart));
        Assert.Equal(0.5m, report.Rate);
        Assert.Equal(3, report.ByParty.Count);
        Assert.Contains(report.ByParty, x => x is { Label: "Facility", ReasonName: "Census low", BeforeStart: 1, AfterStart: 0 });
        Assert.Contains(report.ByParty, x => x is { Label: "Clinician", ReasonName: "Found another job", BeforeStart: 0, AfterStart: 1 });
        Assert.Equal(12, report.Months.Count);
        Assert.Equal("recruiter", report.GroupBy);
        Assert.Equal(5, report.MinimumSampleSize);
    }

    [Fact]
    public async Task ARowFromBeforeTheChunk_IsUnknownWho_AndUnknownWhy()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        PlaceMany(world, 5);
        Place(world, -20, AssignmentStatusConstants.EndedEarly); // no CancelledBy, no reason

        var report = await Report();

        var row = Assert.Single(report.ByParty);
        Assert.Null(row.CancelledBy);
        Assert.Equal(("Unknown", "Unknown", 0, 1), (row.Label, row.ReasonName, row.BeforeStart, row.AfterStart));
    }

    [Fact]
    public async Task GroupedByRecruiter_TheJobsRecruiterIsCredited_AndNobodyIsUnassigned()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var rita = SeedUser("Rita");
        var ritasJob = SeedJob(world, title: "Rita's job");
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == ritasJob).RecruiterUserId = rita;
            context.SaveChanges();
        }

        PlaceMany(world, 5, jobId: ritasJob);
        Place(world, -20, AssignmentStatusConstants.Cancelled, AssignmentCancelledByConstants.Clinician, "Did not show", jobId: ritasJob);
        PlaceMany(world, 5); // the world's job has no recruiter

        var report = await Report("recruiter");

        Assert.Equal(["Rita User", "Unassigned"], report.Groups.Select(x => x.Label));
        Assert.Equal(rita.ToString(), report.Groups[0].Key);
        Assert.Equal((6, 1, 0), (report.Groups[0].DueToStart, report.Groups[0].BeforeStart, report.Groups[0].AfterStart));
        Assert.Null(report.Groups[1].Key);
        Assert.Equal(5, report.Groups[1].DueToStart);
    }

    [Fact]
    public async Task GroupedByClient_TheFacilitysClientIsCredited_AndAnAssignmentWithoutAFacilityIsUnknown()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (clientId, facilityId) = SeedClientWithFacility("Mercy Health");
        PlaceMany(world, 5, facilityId: facilityId);
        PlaceMany(world, 5);

        var report = await Report("client");

        Assert.Equal(["Mercy Health", "Unknown"], report.Groups.Select(x => x.Label));
        Assert.Equal(clientId.ToString(), report.Groups[0].Key);
        Assert.Null(report.Groups[1].Key);
    }

    [Fact]
    public async Task GroupedBySpecialty_TheJobsSpecialtyIsUsed_AndNoneIsUnknown()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var icu = SeedJob(world, title: "ICU job");
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == icu).Specialty = "ICU";
            context.SaveChanges();
        }

        PlaceMany(world, 5, jobId: icu);
        PlaceMany(world, 5);

        var report = await Report("SPECIALTY");

        Assert.Equal(["ICU", "Unknown"], report.Groups.Select(x => x.Label));
        Assert.Equal("ICU", report.Groups[0].Key);
        Assert.Null(report.Groups[1].Key);
    }

    [Fact]
    public async Task AConfidentialJob_IsLeftOut_ForACallerWhoCannotSeeIt()
    {
        var world = SeedWorld(confidentialJob: true);
        PlaceMany(world, 6);
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var hidden = await Report();

        Assert.Equal(0, hidden.DueToStart);
        Assert.True(hidden.IsSuppressed);

        SignInAsAdmin();
        Assert.Equal(6, (await Report()).DueToStart);
    }

    [Fact]
    public async Task ABadGroupByOrRange_Is422()
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<RequestValidationException>(() => Report("facility"));
        await Assert.ThrowsAsync<RequestValidationException>(() => Service().GetFallOffs(Today, Today.AddDays(-1), null));
        await Assert.ThrowsAsync<RequestValidationException>(() => Service().GetFallOffs(Today.AddDays(-366), Today, null));
    }

    // ---- Chunk 67b: the evaluation report

    private Task<EvaluationReportModel> Evaluations(int daysBack = 60) => Service().GetEvaluations(Today.AddDays(-daysBack), Today);

    private Guid Facility(string name, string client = "Mercy Health")
        => SeedClientWithFacility(client, name).FacilityId;

    /// <summary>Five staff ratings of the given facility, recorded <paramref name="daysAgo"/> days ago.</summary>
    private void Rate(Guid facilityId, int count, int rating = 4, int daysAgo = 10, Guid? recruiter = null)
    {
        var candidate = SeedCandidate("Rated", $"Nurse{++_placed}");
        for (var i = 0; i < count; i++)
            SeedEvaluatedPlacement(i == 0 ? candidate : SeedCandidate("Rated", $"Nurse{++_placed}"), facilityId, doNotReturn: false, rating: rating, wouldRehire: true, recordedAt: Now.AddDays(-daysAgo), recruiterUserId: recruiter);
    }

    [Fact]
    public async Task TheEvaluationReport_RanksFacilitiesByAverageRating_WithClientAndWouldRehire_AndSmallFacilitiesShowOnlyTheirN()
    {
        SignInAsAdmin();
        var oak = Facility("Oak Valley");
        var pine = Facility("Pine Ridge", "Sutter Health");
        var tiny = Facility("Tiny Clinic");
        Rate(pine, 5, rating: 3);
        Rate(oak, 6, rating: 5);
        Rate(tiny, 2, rating: 5);

        var report = await Evaluations();

        Assert.Equal(["Oak Valley", "Pine Ridge", "Tiny Clinic"], report.Facilities.Select(x => x.FacilityName));
        Assert.Equal((6, 5.0m, 1m, "Mercy Health", false), (report.Facilities[0].RatedCount, report.Facilities[0].AverageRating, report.Facilities[0].WouldRehireRate, report.Facilities[0].ClientName, report.Facilities[0].IsSuppressed));
        Assert.Equal("Sutter Health", report.Facilities[1].ClientName);
        Assert.True(report.Facilities[2].IsSuppressed);
        Assert.Equal(2, report.Facilities[2].RatedCount);
        Assert.Null(report.Facilities[2].AverageRating);
        Assert.Equal(5, report.MinimumSampleSize);
    }

    [Fact]
    public async Task TheFacilityRatings_CoverEvaluationsRecordedInTheRange_FromBothSources()
    {
        SignInAsAdmin();
        var oak = Facility("Oak Valley");
        Rate(oak, 3, daysAgo: 10);
        Rate(oak, 2, daysAgo: 100);  // recorded before the range
        var contact = SeedCandidate("Contact", "Answered");
        SeedEvaluatedPlacement(contact, oak, doNotReturn: false, rating: 2, source: AssignmentEvaluationSourceConstants.ClientContact, recordedAt: Now.AddDays(-5));
        SeedEvaluatedPlacement(SeedCandidate("Contact", "Second"), oak, doNotReturn: false, rating: 2, source: AssignmentEvaluationSourceConstants.ClientContact, recordedAt: Now.AddDays(-5));

        var row = Assert.Single((await Evaluations()).Facilities);

        Assert.Equal(5, row.RatedCount);
        Assert.Equal(3.2m, row.AverageRating);
    }

    [Fact]
    public async Task AnEvaluationOfAnAssignmentWithNoFacility_IsInTheUnknownFacilityRow()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        for (var i = 0; i < 5; i++)
        {
            var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: SeedCandidate("No", $"Facility{i}"));
            var assignment = SeedAssignment(ticket, Today.AddDays(-30), Today.AddDays(60));
            using var context = OpenTenantContext();
            context.AssignmentEvaluation.Add(new TenantEntity.AssignmentEvaluation { AssignmentId = assignment, Source = AssignmentEvaluationSourceConstants.Staff, Rating = 4, RecordedByUserId = Guid.NewGuid(), RecordedAt = Now.AddDays(-3) });
            context.SaveChanges();
        }

        var row = Assert.Single((await Evaluations()).Facilities);

        Assert.Equal((null, "Unknown facility", 5, 4.0m), (row.FacilityId, row.FacilityName, row.RatedCount, row.AverageRating));
    }

    [Fact]
    public async Task TheDoNotReturnRate_IsPerRecruiter_OverNonCancelledPlacementsStartedInTheRange_ClearedOnesStillCount_AndUnassignedIsItsOwnRow()
    {
        SignInAsAdmin();
        var oak = Facility("Oak Valley");
        var rita = SeedUser("Rita");
        for (var i = 0; i < 4; i++)
            SeedEvaluatedPlacement(SeedCandidate("Plain", $"Placement{i}"), oak, doNotReturn: false, rating: 4, start: Today.AddDays(-30), recruiterUserId: rita);
        SeedEvaluatedPlacement(SeedCandidate("Barred", "One"), oak, start: Today.AddDays(-30), recruiterUserId: rita);
        SeedEvaluatedPlacement(SeedCandidate("Barred", "Two"), oak, cleared: true, start: Today.AddDays(-20), recruiterUserId: rita);                       // cleared later: still ever set
        SeedEvaluatedPlacement(SeedCandidate("Barred", "Cancelled"), oak, start: Today.AddDays(-20), status: AssignmentStatusConstants.Cancelled, recruiterUserId: rita); // never started: left out
        SeedEvaluatedPlacement(SeedCandidate("Barred", "Later"), oak, start: Today.AddDays(-200), recruiterUserId: rita);                                      // started before the range
        for (var i = 0; i < 5; i++)
            SeedEvaluatedPlacement(SeedCandidate("Nobody", $"Owns{i}"), oak, doNotReturn: false, rating: 4, start: Today.AddDays(-10));

        var report = await Evaluations();

        Assert.Equal(["Rita User", "Unassigned"], report.Recruiters.Select(x => x.Name));
        var ritaRow = report.Recruiters[0];
        Assert.Equal(rita, ritaRow.RecruiterUserId);
        Assert.Equal((6, 2, 0.333m, false), (ritaRow.Placements, ritaRow.DoNotReturns, ritaRow.Rate, ritaRow.IsSuppressed));
        Assert.Equal((5, 0), (report.Recruiters[1].Placements, report.Recruiters[1].DoNotReturns));
        Assert.Null(report.Recruiters[1].RecruiterUserId);
    }

    [Fact]
    public async Task AConfidentialJobsPlacements_AreLeftOut_ForACallerWhoCannotSeeIt()
    {
        var world = SeedWorld(confidentialJob: true);
        var oak = Facility("Oak Valley");
        for (var i = 0; i < 6; i++)
        {
            var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: SeedCandidate("Secret", $"Placement{i}"));
            var assignment = SeedAssignment(ticket, Today.AddDays(-30), Today.AddDays(60));
            using var context = OpenTenantContext();
            context.Assignment.Single(x => x.Id == assignment).FacilityId = oak;
            context.AssignmentEvaluation.Add(new TenantEntity.AssignmentEvaluation { AssignmentId = assignment, Source = AssignmentEvaluationSourceConstants.Staff, Rating = 5, RecordedByUserId = Guid.NewGuid(), RecordedAt = Now.AddDays(-3) });
            context.SaveChanges();
        }

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        var hidden = await Evaluations();
        Assert.Empty(hidden.Facilities);
        Assert.Empty(hidden.Recruiters);

        SignInAsAdmin();
        var visible = await Evaluations();
        Assert.Equal(6, Assert.Single(visible.Facilities).RatedCount);
        Assert.Equal(6, Assert.Single(visible.Recruiters).Placements);
    }

    [Fact]
    public async Task TheEvaluationReport_ABadRangeIs422_AndAnEmptyTenantIsEmpty()
    {
        SignInAsAdmin();

        await Assert.ThrowsAsync<RequestValidationException>(() => Service().GetEvaluations(Today, Today.AddDays(-1)));
        await Assert.ThrowsAsync<RequestValidationException>(() => Service().GetEvaluations(Today.AddDays(-366), Today));
        var report = await Evaluations();
        Assert.Empty(report.Facilities);
        Assert.Empty(report.Recruiters);
        Assert.Contains("withheld", report.Summary);
    }

    [Fact]
    public async Task AnEmptyTenant_IsSuppressedWithNothingDue_AndStillHasTwelveMonths()
    {
        SignInAsAdmin();

        var report = await Report();

        Assert.True(report.IsSuppressed);
        Assert.Equal(0, report.DueToStart);
        Assert.Equal(12, report.Months.Count);
        Assert.Empty(report.Groups);
    }

    // ---- Chunk 67c: retention cohorts and the clinician lifetime table

    private static readonly DateOnly RetentionFrom = new(2025, 10, 1);

    private Task<RetentionCohortReportModel> Retention(int months = 12) => Service().GetRetentionCohorts(months, RetentionFrom, Today);

    /// <summary>A person (a candidate row, optionally with an e-mail) with one assignment on a Hired ticket of the given job.</summary>
    private Guid Person(World world, DateOnly start, DateOnly end, string? email = null, AssignmentStatusConstants? status = null, Guid? candidateId = null, Guid? jobId = null)
    {
        var candidate = candidateId ?? SeedCandidate($"R{++_placed:000}", "Clinician");
        if (email != null && candidateId == null)
        {
            using var context = OpenTenantContext();
            context.Candidate.Single(x => x.Id == candidate).Email = email;
            context.SaveChanges();
        }

        var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: candidate, jobId: jobId);
        return SeedAssignment(ticket, start, end, status);
    }

    private Guid CandidateOf(Guid assignmentId)
    {
        using var context = OpenTenantContext();
        return context.Assignment.Single(x => x.Id == assignmentId).CandidateId;
    }

    private void SetRates(Guid assignmentId, decimal pay, decimal bill)
    {
        using var context = OpenTenantContext();
        var row = context.Assignment.Single(x => x.Id == assignmentId);
        row.PayRate = pay;
        row.BillRate = bill;
        row.RatePeriod = AssignmentRatePeriodConstants.Weekly;
        context.SaveChanges();
    }

    [Fact]
    public async Task Retention_AClinicianIsOnePersonByEmail_ACancelledAssignmentIsIgnored_AndAnotherStartWithinThirtyDaysIsARedeploy()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var junes = new List<Guid>();
        for (var i = 0; i < 5; i++)
            junes.Add(Person(world, new DateOnly(2026, 6, 10), new DateOnly(2026, 6, 30), email: $"Person{i}@Example.test"));

        // Person 0 returns in August on a second candidate row with the same e-mail in other letters; person 1's July booking was cancelled; person 2 is re-placed on July 15 (day 15 after the end).
        Person(world, new DateOnly(2026, 8, 10), new DateOnly(2026, 8, 31), email: " person0@example.TEST ");
        Person(world, new DateOnly(2026, 7, 5), new DateOnly(2026, 7, 31), email: "person1@example.test", status: AssignmentStatusConstants.Cancelled);
        Person(world, new DateOnly(2026, 7, 15), new DateOnly(2026, 7, 31), email: "person2@example.test");

        var report = await Retention();

        var cohort = Assert.Single(report.Cohorts);
        Assert.Equal((new DateOnly(2026, 6, 1), 5, false), (cohort.CohortMonth, cohort.Size, cohort.IsSuppressed));
        var retained = cohort.Cells.ToDictionary(x => x.Offset, x => x.Retained);
        Assert.Equal((5, 1, 1, 0), (retained[0], retained[1], retained[2], retained[3]));
        Assert.Equal(4, cohort.Cells.Count); // June to September: the triangle stops at today
        Assert.True(cohort.Cells[^1].IsPartial);
        // Ended in range: five June assignments, person 0's August one and person 2's July one; only person 2 was re-placed within 30 days of an end.
        Assert.Equal((7, 1, false), (report.Redeploy.Ended, report.Redeploy.Redeployed, report.Redeploy.IsSuppressed));
        Assert.Equal(("Unassigned", 7), (report.RedeployByRecruiter[0].Label, report.RedeployByRecruiter[0].Ended));
        Assert.Equal(("Unknown", 7), (report.RedeployBySpecialty[0].Label, report.RedeployBySpecialty[0].Ended));
        Assert.Equal(30, report.WindowDays);
    }

    [Fact]
    public async Task Retention_AConfidentialJobsClinicians_AreLeftOut_ForACallerWhoCannotSeeIt()
    {
        var world = SeedWorld(confidentialJob: true);
        for (var i = 0; i < 6; i++)
            Person(world, new DateOnly(2026, 6, 10), new DateOnly(2026, 6, 30));

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        var hidden = await Retention();
        Assert.Empty(hidden.Cohorts);
        Assert.Equal(0, hidden.Redeploy.Ended);

        SignInAsAdmin();
        var visible = await Retention();
        Assert.Equal(6, Assert.Single(visible.Cohorts).Size);
        Assert.Equal(6, visible.Redeploy.Ended);
    }

    [Fact]
    public async Task Retention_ABadMonthsOrRange_Is422()
    {
        SignInAsAdmin();

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Retention(2));
        Assert.Equal("invalid_months", ex.Code);
        await Assert.ThrowsAsync<CodedUnprocessableException>(() => Retention(25));
        await Assert.ThrowsAsync<RequestValidationException>(() => Service().GetRetentionCohorts(12, Today, Today.AddDays(-1)));
        await Assert.ThrowsAsync<RequestValidationException>(() => Service().GetRetentionCohorts(12, Today.AddDays(-366), Today));
        Assert.Empty((await Retention()).Cohorts);
    }

    [Fact]
    public async Task Ltv_WithViewRates_RanksByGrossProfit_AndAnUnratedAssignmentFlagsTheRow()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var rich = Person(world, new DateOnly(2026, 9, 1), new DateOnly(2026, 12, 31), email: "rich@example.test");
        SetRates(rich, 1000m, 1500m); // 500 a week; 30 days to date
        var cheap = Person(world, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), email: "cheap@example.test");
        SetRates(cheap, 1000m, 1200m); // 200 a week; 30 days
        Person(world, new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31), email: "cheap@example.test"); // no rates
        Person(world, new DateOnly(2026, 10, 5), new DateOnly(2026, 12, 31), email: "later@example.test"); // not started: not a row
        Person(world, new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 31), email: "cancelled@example.test", status: AssignmentStatusConstants.Cancelled);

        var report = await Service().GetClinicianLtv(20);

        Assert.True(report.CanViewRates);
        Assert.Equal(2, report.Rows.Count);
        var first = report.Rows[0];
        Assert.Equal((CandidateOf(rich), 1, 4.3m, 2142.86m, false), (first.CandidateId, first.Assignments, first.WeeksWorked, first.GrossProfit, first.HasUnratedAssignments));
        var second = report.Rows[1];
        Assert.Equal((2, 8.7m, 857.14m, true), (second.Assignments, second.WeeksWorked, second.GrossProfit, second.HasUnratedAssignments));
        Assert.Equal((new DateOnly(2026, 6, 1), new DateOnly(2026, 7, 31)), (second.FirstStart, second.LastEnd));
    }

    [Fact]
    public async Task Ltv_WithoutViewRates_RanksByWeeks_AndGrossProfitIsNull_NotA403()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var rich = Person(world, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30), email: "rich@example.test");
        SetRates(rich, 1000m, 1500m);
        Person(world, new DateOnly(2026, 4, 1), new DateOnly(2026, 6, 30), email: "long@example.test");

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        var report = await Service().GetClinicianLtv(20);

        Assert.False(report.CanViewRates);
        Assert.Equal([13.0m, 4.3m], report.Rows.Select(x => x.WeeksWorked));
        Assert.All(report.Rows, x => { Assert.Null(x.GrossProfit); Assert.False(x.HasUnratedAssignments); });
    }

    [Fact]
    public async Task Ltv_AConfidentialJobsClinicians_AreLeftOut_ForACallerWithoutAccess_AndABadTopIs422()
    {
        var world = SeedWorld(confidentialJob: true);
        Person(world, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30));

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        Assert.Empty((await Service().GetClinicianLtv(20)).Rows);

        SignInAsAdmin();
        Assert.Single((await Service().GetClinicianLtv(20)).Rows);
        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().GetClinicianLtv(4));
        Assert.Equal("invalid_top", ex.Code);
        await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().GetClinicianLtv(101));
    }
}
