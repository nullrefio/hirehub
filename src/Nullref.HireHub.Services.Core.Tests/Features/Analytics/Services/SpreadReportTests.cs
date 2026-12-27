using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 62a: <c>GetSpread</c> end to end on the in-memory database. Dates are written relative to <see cref="Monday"/> (2026-03-02), so nothing depends on the wall clock. Covers the permission (ViewRates is checked by the service, so an export cannot
/// skip it), grouping by client, facility and recruiter, the small-N rule, a rate change recorded at an extension, the recruiter hand-over, cancelled and ended-early assignments, and confidential jobs.
/// </summary>
public class SpreadReportTests : BoardSignalsTestBase
{
    private static readonly DateOnly Monday = new(2026, 3, 2);
    private static readonly DateOnly Sunday = Monday.AddDays(6);

    private AnalyticsService BuildAnalytics() => GetService<AnalyticsService>(GetJobAuthorizationService());

    private void SignIn(bool rates = true, bool confidential = true)
    {
        var permissions = new List<PermissionConstants> { PermissionConstants.ViewAnalytics };
        if (rates)
            permissions.Add(PermissionConstants.ViewRates);
        if (confidential)
            permissions.Add(PermissionConstants.ViewConfidentialJobs);
        SignInAsUserWithPermissions(permissions.ToArray());
    }

    /// <summary>A Hired ticket with an assignment that runs from day <paramref name="startDay"/> to <paramref name="endDay"/> after <see cref="Monday"/> at these rates.</summary>
    private Guid Place(World world, int startDay, int endDay, decimal? pay, decimal? bill, AssignmentRatePeriodConstants? period = AssignmentRatePeriodConstants.Hourly, decimal? hours = 36m,
        Guid? facilityId = null, Guid? jobId = null, AssignmentStatusConstants? stored = null, Guid? assignee = null)
    {
        var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: SeedCandidate("Nurse", Guid.NewGuid().ToString("N")[..6]), jobId: jobId);
        var assignment = SeedAssignment(ticket, Monday.AddDays(startDay), Monday.AddDays(endDay), stored);
        using var context = OpenTenantContext();
        var row = context.Assignment.Single(x => x.Id == assignment);
        row.PayRate = pay;
        row.BillRate = bill;
        row.RatePeriod = period;
        row.GuaranteedHoursPerWeek = hours;
        row.FacilityId = facilityId;
        if (assignee != null)
            context.Ticket.Single(x => x.Id == ticket).AssignedToUserId = assignee;
        context.SaveChanges();
        return assignment;
    }

    private void AddChange(Guid assignmentId, int oldEndDay, int newEndDay, decimal? prevPay, decimal? prevBill, decimal? newPay, decimal? newBill)
    {
        using var context = OpenTenantContext();
        context.AssignmentExtension.Add(new TenantEntity.AssignmentExtension
        {
            AssignmentId = assignmentId, PreviousEndDate = Monday.AddDays(oldEndDay), NewEndDate = Monday.AddDays(newEndDay), CreatedByUserId = Guid.NewGuid(),
            PreviousPayRate = prevPay, PreviousBillRate = prevBill, NewPayRate = newPay, NewBillRate = newBill,
        });
        context.SaveChanges();
    }

    // ---- permission and validation

    [Fact]
    public async Task WithoutViewRates_TheServiceRefuses_EvenForSomeoneWithViewAnalytics()
    {
        SignIn(rates: false);

        var ex = await Assert.ThrowsAsync<CodedForbiddenException>(() => BuildAnalytics().GetSpread(Monday, Sunday, null));

        Assert.Equal("view_rates_required", ex.Code);
    }

    [Fact]
    public async Task AnUnknownGroupBy_AFromAfterTo_AndAMoreThanAYearRange_Are422()
    {
        SignIn();

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildAnalytics().GetSpread(Monday, Sunday, "specialty"));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildAnalytics().GetSpread(Sunday, Monday, null));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildAnalytics().GetSpread(Monday, Monday.AddDays(366), null));
        Assert.NotNull(await BuildAnalytics().GetSpread(Monday, Monday.AddDays(365), null));
    }

    [Fact]
    public async Task AnEmptyTenant_GivesAnEmptySuppressedReport()
    {
        SignIn();

        var report = await BuildAnalytics().GetSpread(Monday, Sunday, null);

        Assert.True(report.IsSuppressed);
        Assert.Equal(0, report.AssignmentCount);
        Assert.Empty(report.Rows);
        Assert.Equal("client", report.GroupBy);
        Assert.Equal([MarginBandConstants.Thin, MarginBandConstants.Healthy, MarginBandConstants.Strong], report.Bands.Select(x => x.Band));
    }

    // ---- grouping and the small-N rule

    [Fact]
    public async Task ByClient_SumsEachClientsWeek_AndWithholdsTheSmallOnes()
    {
        SignIn();
        var world = SeedWorld();
        var (_, facilityA) = SeedClientWithFacility("Mercy Health", "Mercy North");
        var (_, facilityB) = SeedClientWithFacility("Kaiser", "Kaiser West");
        for (var i = 0; i < 5; i++)
            Place(world, 0, 27, 50m, 70m, facilityId: facilityA);   // 720 a week each
        Place(world, 0, 27, 60m, 100m, facilityId: facilityB);
        Place(world, 0, 27, 60m, 100m, facilityId: facilityB);
        Place(world, 0, 27, 60m, 100m);                          // no facility, no client

        var report = await BuildAnalytics().GetSpread(Monday, Sunday, null);

        Assert.False(report.IsSuppressed);
        Assert.Equal(8, report.AssignmentCount);
        Assert.Equal(5 * 720m + 3 * 1440m, report.TotalSpread);
        Assert.Equal(["Mercy Health", "Kaiser", "No client"], report.Rows.Select(x => x.Name));
        Assert.Equal(3600m, report.Rows[0].Spread);
        Assert.False(report.Rows[0].IsSuppressed);
        Assert.True(report.Rows[1].IsSuppressed);
        Assert.Equal(2, report.Rows[1].AssignmentCount);
        Assert.Null(report.Rows[1].Spread);
        Assert.True(report.Rows[2].IsUnassigned);
        Assert.True(report.Rows[2].IsSuppressed);
    }

    [Fact]
    public async Task ByFacility_GroupsByFacility_AndFreeTextFacilitiesByTheirText()
    {
        SignIn();
        var world = SeedWorld();
        var (_, north) = SeedClientWithFacility("Mercy Health", "Mercy North");
        for (var i = 0; i < 5; i++)
            Place(world, 0, 27, 50m, 70m, facilityId: north);
        for (var i = 0; i < 5; i++)
        {
            var id = Place(world, 0, 27, 50m, 70m);
            using var context = OpenTenantContext();
            context.Assignment.Single(x => x.Id == id).Facility = i % 2 == 0 ? "St Luke's" : "ST LUKE'S";
            context.SaveChanges();
        }

        var report = await BuildAnalytics().GetSpread(Monday, Sunday, "facility");

        Assert.Equal("facility", report.GroupBy);
        Assert.Equal(2, report.Rows.Count);
        Assert.Equal(["Mercy North (Mercy Health)", "St Luke's"], report.Rows.Select(x => x.Name.ToLowerInvariant() == "st luke's" ? "St Luke's" : x.Name).OrderBy(x => x, StringComparer.Ordinal));
        Assert.All(report.Rows, row => Assert.Equal(5, row.AssignmentCount));
    }

    [Fact]
    public async Task AssignmentsWithoutRates_AreCountedApart()
    {
        SignIn();
        var world = SeedWorld();
        for (var i = 0; i < 5; i++)
            Place(world, 0, 27, 50m, 70m);
        Place(world, 0, 27, null, null);
        Place(world, 0, 27, 50m, 70m, AssignmentRatePeriodConstants.Hourly, null);

        var report = await BuildAnalytics().GetSpread(Monday, Sunday, null);

        Assert.Equal(5, report.AssignmentCount);
        Assert.Equal(2, report.AssignmentsWithoutRates);
        Assert.Equal(3600m, report.TotalSpread);
    }

    [Fact]
    public async Task HourlyAndWeeklyRates_BothGiveTheWeeklyMargin()
    {
        SignIn();
        var world = SeedWorld();
        for (var i = 0; i < 3; i++)
            Place(world, 0, 27, 50m, 70m);                                             // 720
        for (var i = 0; i < 2; i++)
            Place(world, 0, 27, 2000m, 2500m, AssignmentRatePeriodConstants.Weekly);   // 500

        var report = await BuildAnalytics().GetSpread(Monday, Sunday, null);

        Assert.Equal(3 * 720m + 2 * 500m, report.TotalSpread);
    }

    // ---- days: range, cancelled, ended early

    [Fact]
    public async Task OnlyTheDaysInsideTheRangeCount_AndACancelledAssignmentNeverRan()
    {
        SignIn();
        var world = SeedWorld();
        for (var i = 0; i < 5; i++)
            Place(world, -3, 2, 50m, 70m);                                             // Saturday before to Wednesday: 3 days in the range
        Place(world, 0, 27, 50m, 70m, stored: AssignmentStatusConstants.Cancelled);

        var report = await BuildAnalytics().GetSpread(Monday, Sunday, null);

        Assert.Equal(5, report.AssignmentCount);
        Assert.Equal(Math.Round(5 * 3 * 720m / 7, 2), report.TotalSpread);
    }

    [Fact]
    public async Task AnAssignmentEndedEarly_CountsToItsLastDayWorked()
    {
        SignIn();
        var world = SeedWorld();
        for (var i = 0; i < 4; i++)
            Place(world, 0, 27, 50m, 70m);
        var ended = Place(world, 0, 27, 50m, 70m, stored: AssignmentStatusConstants.EndedEarly);
        using (var context = OpenTenantContext())
        {
            var row = context.Assignment.Single(x => x.Id == ended);
            row.PlannedEndDate = row.EndDate;
            row.EndDate = Monday.AddDays(1);   // last day worked: Tuesday, 2 days in the week
            context.SaveChanges();
        }

        var report = await BuildAnalytics().GetSpread(Monday, Sunday, null);

        Assert.Equal(Math.Round(4 * 720m + 2 * 720m / 7, 2), report.TotalSpread);
    }

    // ---- rate change mid-assignment

    [Fact]
    public async Task ARateChangeAtAnExtension_LiftsOnlyTheWeeksAfterTheOldEnd()
    {
        SignIn();
        var world = SeedWorld();
        for (var i = 0; i < 5; i++)
        {
            // Two weeks at 50/70, extended by two weeks at 55/80 (the rates on the row are the current ones).
            var id = Place(world, 0, 27, 55m, 80m);
            AddChange(id, 13, 27, 50m, 70m, 55m, 80m);
        }

        var firstTwoWeeks = await BuildAnalytics().GetSpread(Monday, Monday.AddDays(13), null);
        var lastTwoWeeks = await BuildAnalytics().GetSpread(Monday.AddDays(14), Monday.AddDays(27), null);
        var all = await BuildAnalytics().GetSpread(Monday, Monday.AddDays(27), null);

        Assert.Equal(5 * 720m * 2, firstTwoWeeks.TotalSpread);
        Assert.Equal(5 * 900m * 2, lastTwoWeeks.TotalSpread);
        Assert.Equal(5 * (720m * 2 + 900m * 2), all.TotalSpread);
        Assert.Equal(5 * 810m, all.TotalSpreadPerWeek);
    }

    // ---- recruiters

    [Fact]
    public async Task ByRecruiter_CreditsEachDayToTheRecruiterOnTheJobThatDay()
    {
        SignIn();
        var world = SeedWorld();
        var ann = SeedUser("Ann");
        var ben = SeedUser("Ben");
        using (var context = OpenTenantContext())
        {
            context.JobRecruiterHistory.Add(new TenantEntity.JobRecruiterHistory { JobId = world.JobId, RecruiterUserId = ann, ValidFrom = Monday.AddDays(-60).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), ValidTo = Monday.AddDays(7).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) });
            context.JobRecruiterHistory.Add(new TenantEntity.JobRecruiterHistory { JobId = world.JobId, RecruiterUserId = ben, ValidFrom = Monday.AddDays(7).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) });
            context.Job.Single(x => x.Id == world.JobId).RecruiterUserId = ben;
            context.SaveChanges();
        }

        for (var i = 0; i < 5; i++)
            Place(world, 0, 27, 50m, 70m);

        var report = await BuildAnalytics().GetSpread(Monday, Monday.AddDays(13), "recruiter");

        Assert.Equal(["Ann User", "Ben User"], report.Rows.Select(x => x.Name).OrderBy(x => x));
        Assert.All(report.Rows, row => Assert.Equal(3600m, row.Spread));
        Assert.Equal(5, report.AssignmentCount);
    }

    [Fact]
    public async Task ByRecruiter_FallsBackToTheTicketAssignee_ThenTheJobsRecruiter_ThenUnassigned()
    {
        SignIn();
        var world = SeedWorld();
        var cara = SeedUser("Cara");
        for (var i = 0; i < 5; i++)
            Place(world, 0, 27, 50m, 70m, assignee: cara);   // no history, no job recruiter: the ticket's assignee
        for (var i = 0; i < 5; i++)
            Place(world, 0, 27, 50m, 70m);                    // nobody at all

        var report = await BuildAnalytics().GetSpread(Monday, Sunday, "recruiter");

        Assert.Equal("Cara User", report.Rows[0].Name);
        Assert.Equal(5, report.Rows[0].AssignmentCount);
        Assert.True(report.Rows[1].IsUnassigned);
        Assert.Equal("Unassigned", report.Rows[1].Name);
    }

    // ---- confidential jobs

    [Fact]
    public async Task AssignmentsOnAConfidentialJob_AreLeftOutForSomeoneWhoCannotSeeIt()
    {
        var world = SeedWorld();
        var secret = SeedWorld(confidentialJob: true, jobTitle: "Secret search");
        for (var i = 0; i < 5; i++)
            Place(world, 0, 27, 50m, 70m);
        for (var i = 0; i < 5; i++)
            Place(secret, 0, 27, 50m, 70m, jobId: secret.JobId);

        SignIn(confidential: false);
        var hidden = await BuildAnalytics().GetSpread(Monday, Sunday, null);
        SignIn(confidential: true);
        var shown = await BuildAnalytics().GetSpread(Monday, Sunday, null);

        Assert.Equal(5, hidden.AssignmentCount);
        Assert.Equal(10, shown.AssignmentCount);
    }
}
