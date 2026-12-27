using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Assignment;

/// <summary>
/// Chunk 64b: <c>assignments/clear-to-start</c> end to end on the in-memory database, with today = 2026-09-30 (the board-signals clock). Window edges (today is not in, day 14 is), only Scheduled assignments, only jobs with required credentials,
/// the readiness judged to the assignment's last day, the GP at stake (null without ViewRates), the 422 for a bad look-ahead and confidential jobs.
/// </summary>
public class ClearToStartServiceTests : CredentialReadinessTestBase
{
    private sealed class FixedClockService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService)
        : ClearToStartService(serviceConfiguration, jobAuthorizationService)
    {
        protected override DateOnly Today() => DateOnly.FromDateTime(Now);
    }

    private ClearToStartService Service() => GetService<FixedClockService>(GetJobAuthorizationService());

    private static readonly PermissionConstants[] WithRates = [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewRates];

    private Guid _bls;

    /// <summary>A Hired ticket with an assignment from <paramref name="startOffset"/> to <paramref name="endOffset"/> days after today, on a job that requires BLS (unless <paramref name="require"/> is false), at 720 a week.</summary>
    private (Guid Assignment, Guid Candidate) Starting(World world, string first, int startOffset, int endOffset = 90, bool require = true, bool confidential = false, string? email = null,
        AssignmentStatusConstants? stored = null)
    {
        if (_bls == Guid.Empty)
            _bls = SeedType("BLS");
        var job = SeedJob(world, confidential: confidential, title: $"{first} job");
        if (require)
            Require(job, _bls);
        var candidate = SeedCandidate(first, "Nurse");
        if (email != null)
            SetEmail(candidate, email);
        var ticket = SeedTicket(world, stageId: world.HiredStageId, jobId: job, candidateId: candidate);
        var assignment = SeedAssignment(ticket, Today.AddDays(startOffset), Today.AddDays(endOffset), stored);
        using var context = OpenTenantContext();
        var row = context.Assignment.Single(x => x.Id == assignment);
        row.PayRate = 50m;
        row.BillRate = 70m;
        row.RatePeriod = AssignmentRatePeriodConstants.Hourly;
        row.GuaranteedHoursPerWeek = 36m;
        context.SaveChanges();
        return (assignment, candidate);
    }

    [Fact]
    public async Task TheWindow_ExcludesToday_IncludesDayFourteen_AndExcludesDayFifteen()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        Starting(world, "Started", -3);
        Starting(world, "Today", 0);
        Starting(world, "Tomorrow", 1);
        Starting(world, "Edge", 14);
        Starting(world, "Beyond", 15);

        var model = await Service().List();

        Assert.Equal(["Tomorrow Nurse", "Edge Nurse"], model.Items.Select(x => x.CandidateName));
        Assert.Equal(14, model.Days);
        Assert.Equal(Today, model.Today);
        Assert.Equal([1, 14], model.Items.Select(x => x.DaysToStart));
    }

    [Fact]
    public async Task OnlyScheduledAssignmentsAreListed_NotCancelledOrEndedEarly_AndNotJobsWithoutRequirements()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        Starting(world, "Scheduled", 5);
        Starting(world, "Cancelled", 5, stored: AssignmentStatusConstants.Cancelled);
        Starting(world, "Early", 5, stored: AssignmentStatusConstants.EndedEarly);
        Starting(world, "NoRequirements", 5, require: false);

        var model = await Service().List();

        Assert.Equal("Scheduled Nurse", Assert.Single(model.Items).CandidateName);
    }

    [Fact]
    public async Task AnUnverifiedCredential_IsListed_WithTheReason_AndAReadyOneIsNot()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        Starting(world, "Unverified", 5, email: "unv@candidate.test");
        Give("unv@candidate.test", _bls, CandidateCredentialStatusConstants.Submitted, Today.AddDays(400));
        Starting(world, "Ready", 5, email: "ready@candidate.test");
        Give("ready@candidate.test", _bls, CandidateCredentialStatusConstants.Verified, Today.AddDays(400));

        var item = Assert.Single((await Service().List()).Items);

        Assert.Equal("Unverified Nurse", item.CandidateName);
        Assert.Equal(1, item.Required);
        Assert.Equal(0, item.Satisfied);
        var missing = Assert.Single(item.Missing);
        Assert.Equal("BLS", missing.Name);
        Assert.Equal(CredentialReadinessReasonConstants.Unverified, missing.Reason);
    }

    [Theory]
    [InlineData(89, true)]    // lapses the day before the last day worked
    [InlineData(90, false)]   // valid through the last day
    [InlineData(91, false)]
    public async Task TheCredentialIsJudgedToTheLastDayOfTheAssignment(int expiresOffset, bool listed)
    {
        var world = SeedWorld();
        SignInAsAdmin();
        Starting(world, "Pat", 5, 90, email: "pat@candidate.test");
        Give("pat@candidate.test", _bls, CandidateCredentialStatusConstants.Verified, Today.AddDays(expiresOffset));

        var items = (await Service().List()).Items;

        Assert.Equal(listed, items.Count == 1);
        if (listed)
            Assert.Equal(CredentialReadinessReasonConstants.ExpiresBeforeEnd, Assert.Single(items[0].Missing).Reason);
    }

    [Fact]
    public async Task TheGp_IsTheSpreadOfTheWholeAssignment_AndTheTotalSumsTheRows()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(WithRates);
        Starting(world, "First", 3, 9);      // 7 days: 720
        Starting(world, "Second", 5, 18);    // 14 days: 1440
        var (noRates, _) = Starting(world, "Third", 6, 12);
        using (var context = OpenTenantContext())
        {
            var row = context.Assignment.Single(x => x.Id == noRates);
            row.PayRate = null;
            row.BillRate = null;
            context.SaveChanges();
        }

        var model = await Service().List();

        Assert.False(model.RatesHidden);
        Assert.Equal([720m, 1440m, null], model.Items.Select(x => x.GpOverAssignment));
        Assert.Equal(2160m, model.TotalGpAtRisk);
    }

    [Fact]
    public async Task WithoutViewRates_EveryMoneyFieldIsNull_ButTheRowsStay()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);
        Starting(world, "Pat", 5);

        var model = await Service().List();

        Assert.True(model.RatesHidden);
        Assert.Null(model.TotalGpAtRisk);
        Assert.Null(Assert.Single(model.Items).GpOverAssignment);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(61)]
    public async Task ABadLookAhead_Is422InvalidDays(int days)
    {
        SignInAsAdmin();

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(() => Service().List(days));

        Assert.Equal("invalid_days", ex.Code);
    }

    [Fact]
    public async Task TheLookAheadIsHonoured_UpToSixtyDays()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        Starting(world, "Near", 5, 100);
        Starting(world, "Far", 45, 100);

        Assert.Single((await Service().List()).Items);
        Assert.Equal(2, (await Service().List(60)).Items.Count);
        Assert.Single((await Service().List(7)).Items);
    }

    [Fact]
    public async Task AConfidentialJob_IsHiddenWithoutAGrant_AndShownWithViewConfidentialJobs()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);
        Starting(world, "Secret", 5, confidential: true);
        Starting(world, "Open", 6);

        Assert.Equal("Open Nurse", Assert.Single((await Service().List()).Items).CandidateName);

        SignInAsUserWithPermissions(PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewConfidentialJobs);
        Assert.Equal(2, (await Service().List()).Items.Count);
    }

    [Fact]
    public async Task TwoAssignmentsOnOneTicket_AreJudgedSeparately()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        var (first, candidate) = Starting(world, "Pat", 5, 20, email: "pat@candidate.test");
        Give("pat@candidate.test", _bls, CandidateCredentialStatusConstants.Verified, Today.AddDays(30));
        Guid ticket;
        using (var context = OpenTenantContext())
            ticket = context.Assignment.Single(x => x.Id == first).TicketId;
        SeedAssignment(ticket, Today.AddDays(8), Today.AddDays(120));   // the same BLS lapses before this one ends

        var items = (await Service().List()).Items;

        Assert.Equal(Today.AddDays(8), Assert.Single(items).StartDate);
        Assert.Equal(candidate, items[0].CandidateId);
    }

    [Fact]
    public async Task TheListIsCutAt200Rows_AndSaysSo()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        _bls = SeedType("BLS");
        var job = SeedJob(world, title: "Many");
        Require(job, _bls);
        for (var i = 0; i < ClearToStartRulesCount + 1; i++)
        {
            var ticket = SeedTicket(world, stageId: world.HiredStageId, jobId: job, candidateId: SeedCandidate($"N{i:000}", "Nurse"));
            SeedAssignment(ticket, Today.AddDays(1 + i % 10), Today.AddDays(90));
        }

        var model = await Service().List();

        Assert.True(model.Truncated);
        Assert.Equal(ClearToStartRulesCount, model.Items.Count);
    }

    private static int ClearToStartRulesCount => Nullref.HireHub.Services.Core.Features.Assignment.Utilities.ClearToStartRules.MaxRows;
}
