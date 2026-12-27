using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 64a: <c>GetBookedGp</c> end to end on the in-memory database. The service reads today from the clock, so dates are written relative to <see cref="Today"/>. Covers the validation of weeks, the 200-with-null-money answer
/// without ViewRates, confidential jobs, the upside band with redeploy outcomes, and the 12-month extension rate.
/// </summary>
public class BookedGpReportTests : BoardSignalsTestBase
{
    private static DateOnly Today => AssignmentRules.TodayUtc();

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

    /// <summary>A Hired ticket with an assignment from <paramref name="startDay"/> to <paramref name="endDay"/> relative to today, 50/70 hourly at 36 hours (720 a week).</summary>
    private Guid Place(World world, int startDay, int endDay, Guid? jobId = null, AssignmentStatusConstants? stored = null)
    {
        var ticket = SeedTicket(world, stageId: world.HiredStageId, candidateId: SeedCandidate("Nurse", Guid.NewGuid().ToString("N")[..6]), jobId: jobId);
        var assignment = SeedAssignment(ticket, Today.AddDays(startDay), Today.AddDays(endDay), stored);
        using var context = OpenTenantContext();
        var row = context.Assignment.Single(x => x.Id == assignment);
        row.PayRate = 50m;
        row.BillRate = 70m;
        row.RatePeriod = AssignmentRatePeriodConstants.Hourly;
        row.GuaranteedHoursPerWeek = 36m;
        context.SaveChanges();
        return assignment;
    }

    private void Outcome(Guid assignmentId, RedeployOutcomeConstants outcome)
    {
        using var context = OpenTenantContext();
        context.AssignmentRedeployOutcome.Add(new TenantEntity.AssignmentRedeployOutcome { AssignmentId = assignmentId, Outcome = outcome, RecordedByUserId = Guid.NewGuid() });
        context.SaveChanges();
        Thread.Sleep(20);   // so the newest outcome is the newest by timestamp
    }

    private void Extend(Guid assignmentId)
    {
        using var context = OpenTenantContext();
        context.AssignmentExtension.Add(new TenantEntity.AssignmentExtension { AssignmentId = assignmentId, PreviousEndDate = Today.AddDays(-30), NewEndDate = Today.AddDays(-10), CreatedByUserId = Guid.NewGuid() });
        context.SaveChanges();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(27)]
    public async Task WeeksOutsideOneToTwentySix_Are422(int weeks)
    {
        SignIn();

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildAnalytics().GetBookedGp(weeks));
    }

    [Fact]
    public async Task AnEmptyTenant_GivesAnEmptySuppressedReport()
    {
        SignIn();

        var report = await BuildAnalytics().GetBookedGp(13);

        Assert.True(report.IsSuppressed);
        Assert.Equal(13, report.Weeks.Count);
        Assert.Equal(0, report.AssignmentCount);
        Assert.Null(report.ExtensionRate);
    }

    [Fact]
    public async Task ContractedGp_SumsTheRunningAssignments_AndTheRunningWeekIsInFull()
    {
        SignIn();
        var world = SeedWorld();
        for (var i = 0; i < 5; i++)
            Place(world, -30, 60);

        var report = await BuildAnalytics().GetBookedGp(2);

        Assert.False(report.IsSuppressed);
        Assert.False(report.RatesHidden);
        Assert.Equal(5, report.AssignmentCount);
        Assert.Equal([3600m, 3600m], report.Weeks.Select(x => x.Contracted!.Value));
        Assert.Equal(7200m, report.TotalContracted);
    }

    [Fact]
    public async Task WithoutViewRates_TheAnswerIs200_WithTheCounts_AndNoMoney()
    {
        SignIn(rates: false);
        var world = SeedWorld();
        for (var i = 0; i < 5; i++)
            Place(world, -30, 60);

        var report = await BuildAnalytics().GetBookedGp(13);

        Assert.True(report.RatesHidden);
        Assert.Equal(5, report.AssignmentCount);
        Assert.Null(report.TotalContracted);
        Assert.Null(report.TotalUpside);
        Assert.Null(report.TotalExpected);
        Assert.All(report.Weeks, x => Assert.Null(x.Contracted));
        Assert.Equal(5, report.Weeks[0].ContractedCount);
    }

    [Fact]
    public async Task AssignmentsOnAConfidentialJob_AreLeftOutForSomeoneWhoCannotSeeIt_AndShownWithViewConfidentialJobs()
    {
        var world = SeedWorld();
        var secret = SeedWorld(confidentialJob: true, jobTitle: "Secret search");
        for (var i = 0; i < 5; i++)
            Place(world, -30, 60);
        for (var i = 0; i < 5; i++)
            Place(secret, -30, 60, jobId: secret.JobId);

        SignIn(confidential: false);
        var hidden = await BuildAnalytics().GetBookedGp(1);
        SignIn(confidential: true);
        var shown = await BuildAnalytics().GetBookedGp(1);

        Assert.Equal(5, hidden.AssignmentCount);
        Assert.Equal(10, shown.AssignmentCount);
    }

    [Fact]
    public async Task TheUpsideBand_FollowsTheNewestOutcome_AndLeavesOutCancelledEndedEarlyAndBeyondTheHorizon()
    {
        SignIn();
        var world = SeedWorld();
        for (var i = 0; i < 5; i++)
            Place(world, -30, 60);   // the base that avoids small N
        Place(world, -30, 9);   // in the band, no outcome
        var notInterested = Place(world, -30, 9);
        Outcome(notInterested, RedeployOutcomeConstants.NotInterested);
        var changedMind = Place(world, -30, 9);
        Outcome(changedMind, RedeployOutcomeConstants.NotInterested);
        Outcome(changedMind, RedeployOutcomeConstants.Extending);   // the newest wins
        Place(world, -30, 9, stored: AssignmentStatusConstants.Cancelled);
        Place(world, -30, 9, stored: AssignmentStatusConstants.EndedEarly);
        Place(world, -30, 200);   // ends beyond a 4-week horizon

        var report = await BuildAnalytics().GetBookedGp(4);

        Assert.Equal(2, report.EndingCount);
        Assert.True(report.TotalUpside > 0);
    }

    [Fact]
    public async Task TheExtensionRate_CountsEndedAssignmentsOfTheLastYear_AndNeedsFive()
    {
        SignIn();
        var world = SeedWorld();
        for (var i = 0; i < 5; i++)
            Place(world, -30, 60);
        var ended = Enumerable.Range(0, 4).Select(_ => Place(world, -100, -10)).ToList();
        Extend(ended[0]);
        Place(world, -500, -400);   // too long ago
        Place(world, -100, -10, stored: AssignmentStatusConstants.Cancelled);

        var fewer = await BuildAnalytics().GetBookedGp(2);
        Assert.Null(fewer.ExtensionRate);
        Assert.Equal(4, fewer.EndedCount);
        Assert.Null(fewer.TotalExpected);

        var fifth = Place(world, -100, -1);
        Extend(fifth);
        Extend(ended[1]);

        var report = await BuildAnalytics().GetBookedGp(2);
        Assert.Equal(5, report.EndedCount);
        Assert.Equal(3, report.ExtendedCount);
        Assert.Equal(0.6m, report.ExtensionRate);
        Assert.NotNull(report.TotalExpected);
    }
}
