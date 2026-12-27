using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>
/// Chunk 52f: the two flow reports (<c>GetStageFlow</c>, <c>GetStageDurations</c>). Every timestamp is written relative to <see cref="Day0"/> (a Sunday,
/// 2026-03-01 UTC), so nothing depends on the wall clock. One pipeline per <see cref="Seed"/>: Applied, Screen, Interview (all Active, targets 2/3/5) and Hired.
/// </summary>
public class StageFlowTests : TestBase
{
    private static readonly DateTime Day0 = new(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
    private static DateOnly D(int offset) => DateOnly.FromDateTime(Day0.AddDays(offset));
    private static DateTime At(int day, int hour = 12) => Day0.AddDays(day).AddHours(hour);

    private AnalyticsService BuildService() => GetService<AnalyticsService>(GetJobAuthorizationService());

    private sealed record World(Guid JobId, Guid Applied, Guid Screen, Guid Interview, Guid Hired, Guid PipelineId, Guid CandidateId);

    private record Move(Guid? From, Guid To, DateTime At, bool Skipped = false);

    private World Seed(bool confidential = false)
    {
        using var context = OpenTenantContext();
        var pipeline = new TenantEntity.Pipeline { Name = $"pipeline-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);

        TenantEntity.PipelineStage Stage(string name, int ordinal, StageKindConstants kind, int? target)
        {
            var stage = new TenantEntity.PipelineStage
            {
                PipelineId = pipeline.Id, Name = name, Ordinal = ordinal, Kind = kind, TargetDays = target, Milestone = StageMilestoneConstants.Applied,
            };
            context.PipelineStage.Add(stage);
            return stage;
        }

        var applied = Stage("Applied", 0, StageKindConstants.Active, 2);
        var screen = Stage("Screen", 1, StageKindConstants.Active, 3);
        var interview = Stage("Interview", 2, StageKindConstants.Active, 5);
        var hired = Stage("Hired", 3, StageKindConstants.Hired, null);
        var job = new TenantEntity.Job { Title = "Staff Nurse", PipelineId = pipeline.Id, IsConfidential = confidential };
        context.Job.Add(job);
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        context.Candidate.Add(candidate);
        context.SaveChanges();

        return new World(job.Id, applied.Id, screen.Id, interview.Id, hired.Id, pipeline.Id, candidate.Id);
    }

    private Guid SeedJob(World world, bool confidential = false)
    {
        using var context = OpenTenantContext();
        var job = new TenantEntity.Job { Title = "Other", PipelineId = world.PipelineId, IsConfidential = confidential };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    /// <summary>A ticket with the given moves (its current stage is the last real one).</summary>
    private Guid SeedTicket(World world, IEnumerable<Move> moves, Guid? jobId = null, bool deleted = false)
    {
        var list = moves.ToList();
        var last = list.Where(x => !x.Skipped).OrderBy(x => x.At).Last();
        using var context = OpenTenantContext();
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"),
            Title = "t",
            CandidateId = world.CandidateId,
            JobId = jobId ?? world.JobId,
            CurrentStageId = last.To,
            CurrentStageEnteredAt = last.At,
            IsDeleted = deleted,
        };
        context.Ticket.Add(ticket);
        foreach (var move in list)
        {
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
            {
                TicketId = ticket.Id, FromStageId = move.From, ToStageId = move.To, OccurredAt = move.At, WasSkipped = move.Skipped,
            });
        }

        context.SaveChanges();
        return ticket.Id;
    }

    /// <summary>A ticket that enters <paramref name="stage"/> on day 0 and leaves it (for Screen) <paramref name="days"/> days later.</summary>
    private Guid SeedStay(World world, Guid stage, int enterDay, double days, Guid? jobId = null)
        => SeedTicket(world,
        [
            new Move(null, stage, At(enterDay, 0)),
            new Move(stage, world.Hired, At(enterDay, 0).AddDays(days)),
        ], jobId);

    private static int[] CountsOn(StageFlowReportModel report, int dayOffset)
        => report.Days.Single(x => x.Date == D(dayOffset)).Counts.ToArray();

    /// <summary>Five tickets applied on day 1, so a job is never suppressed by the small-N rule unless the test says so.</summary>
    private void SeedFiller(World world, int count = 5, int day = 1)
    {
        for (var i = 0; i < count; i++)
        {
            SeedTicket(world, [new Move(null, world.Applied, At(day))]);
        }
    }

    // ------------------------------------------------------------------------------ flow: replay

    [Fact]
    public async Task GetStageFlow_CountsTicketsPerStageAtTheEndOfEachDay_InPipelineOrder()
    {
        var world = Seed();
        // Ticket 1: applied day 1, screen day 3, hired day 5. Ticket 2: applied day 2, screen day 2 (same day, later).
        SeedTicket(world, [new Move(null, world.Applied, At(1)), new Move(world.Applied, world.Screen, At(3)), new Move(world.Screen, world.Hired, At(5))]);
        SeedTicket(world, [new Move(null, world.Applied, At(2, 8)), new Move(world.Applied, world.Screen, At(2, 18))]);
        SeedFiller(world, 3, day: 0);

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(6));

        Assert.False(report.IsSuppressed);
        Assert.Equal(5, report.TicketCount);
        Assert.Equal(new[] { "Applied", "Screen", "Interview", "Hired" }, report.Stages.Select(x => x.StageName));
        Assert.Equal(7, report.Days.Count);
        Assert.All(report.Days, x => Assert.Equal(4, x.Counts.Count));

        Assert.Equal(new[] { 3, 0, 0, 0 }, CountsOn(report, 0)); // fillers only
        Assert.Equal(new[] { 4, 0, 0, 0 }, CountsOn(report, 1)); // + ticket 1
        Assert.Equal(new[] { 4, 1, 0, 0 }, CountsOn(report, 2)); // ticket 2 applied and moved on the same day: end of day = Screen
        Assert.Equal(new[] { 3, 2, 0, 0 }, CountsOn(report, 3)); // ticket 1 to Screen
        Assert.Equal(new[] { 3, 2, 0, 0 }, CountsOn(report, 4));
        Assert.Equal(new[] { 3, 1, 0, 1 }, CountsOn(report, 5)); // ticket 1 hired
    }

    [Fact]
    public async Task GetStageFlow_BackAndForthMove_EndsWhereTheLastMoveBeforeTheDayEndPutTheTicket()
    {
        var world = Seed();
        // A -> B -> A: applied day 0, screen day 2, back to applied day 4.
        SeedTicket(world, [new Move(null, world.Applied, At(0)), new Move(world.Applied, world.Screen, At(2)), new Move(world.Screen, world.Applied, At(4))]);
        SeedFiller(world, 4, day: 0);

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(5));

        Assert.Equal(new[] { 5, 0 }, CountsOn(report, 1).Take(2)); // still applied
        Assert.Equal(new[] { 4, 1 }, CountsOn(report, 2).Take(2)); // in screen
        Assert.Equal(new[] { 4, 1 }, CountsOn(report, 3).Take(2));
        Assert.Equal(new[] { 5, 0 }, CountsOn(report, 4).Take(2)); // back in applied: counted once, in one stage
        Assert.All(report.Days, x => Assert.Equal(5, x.Counts.Sum()));
        Assert.Equal(5, report.TicketCount);
    }

    [Fact]
    public async Task GetStageFlow_TicketCreatedMidRange_IsNotCountedBeforeItsFirstMove()
    {
        var world = Seed();
        SeedFiller(world, 4, day: 0);
        SeedTicket(world, [new Move(null, world.Applied, At(3, 9))]);

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(4));

        Assert.Equal(new[] { 4, 4, 4, 5, 5 }, report.Days.Select(x => x.Counts[0]));
        Assert.Equal(5, report.TicketCount);
    }

    [Fact]
    public async Task GetStageFlow_TicketsCreatedAfterTheRange_AndMovesAfterIt_AreIgnored()
    {
        var world = Seed();
        SeedFiller(world, 5, day: 0);
        SeedTicket(world, [new Move(null, world.Applied, At(10))]); // created after `to`
        SeedTicket(world, [new Move(null, world.Applied, At(0)), new Move(world.Applied, world.Screen, At(5))]); // moved after `to`

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(3));

        Assert.Equal(6, report.TicketCount);
        Assert.Equal(new[] { 6, 0, 0, 0 }, CountsOn(report, 3));
    }

    [Fact]
    public async Task GetStageFlow_TicketAlreadyInTheFunnelBeforeTheRange_IsCountedFromTheFirstDay()
    {
        var world = Seed();
        SeedFiller(world, 5, day: -40);

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(1));

        Assert.Equal(new[] { 5, 0, 0, 0 }, CountsOn(report, 0));
        Assert.Equal(5, report.TicketCount);
    }

    [Fact]
    public async Task GetStageFlow_DeletedTickets_AreExcluded()
    {
        var world = Seed();
        SeedFiller(world, 5, day: 0);
        SeedTicket(world, [new Move(null, world.Applied, At(0))], deleted: true);

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(1));

        Assert.Equal(5, report.TicketCount);
        Assert.Equal(5, CountsOn(report, 1).Sum());
    }

    [Fact]
    public async Task GetStageFlow_SkipRows_DoNotPutTheTicketInTheSkippedStage()
    {
        var world = Seed();
        SeedFiller(world, 4, day: 0);
        // Applied -> Interview on day 2: the synthetic row for Screen shares the timestamp of the real move.
        SeedTicket(world,
        [
            new Move(null, world.Applied, At(0)),
            new Move(world.Applied, world.Screen, At(2), Skipped: true),
            new Move(world.Applied, world.Interview, At(2)),
        ]);

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(3));

        Assert.Equal(new[] { 4, 0, 1, 0 }, CountsOn(report, 2));
        Assert.All(report.Days, x => Assert.Equal(5, x.Counts.Sum()));
    }

    [Fact]
    public async Task GetStageFlow_OnlyCountsTheRequestedJob()
    {
        var world = Seed();
        var otherJob = SeedJob(world);
        SeedFiller(world, 5, day: 0);
        for (var i = 0; i < 3; i++)
        {
            SeedTicket(world, [new Move(null, world.Applied, At(0))], otherJob);
        }

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(0));

        Assert.Equal(5, report.TicketCount);
        Assert.Equal(new[] { 5, 0, 0, 0 }, CountsOn(report, 0));
    }

    [Fact]
    public async Task GetStageFlow_DayEndsAtUtcMidnight()
    {
        var world = Seed();
        SeedFiller(world, 4, day: 0);
        SeedTicket(world, [new Move(null, world.Applied, At(0)), new Move(world.Applied, world.Screen, Day0.AddDays(2).AddTicks(-1))]);
        SeedTicket(world, [new Move(null, world.Applied, At(0)), new Move(world.Applied, world.Screen, Day0.AddDays(2))]);

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(2));

        // Day 1 ends at 2026-03-03T00:00: a move one tick before it counts for day 1's end, a move exactly at it belongs to day 2.
        Assert.Equal(new[] { 5, 1, 0, 0 }, CountsOn(report, 1));
        Assert.Equal(new[] { 4, 2, 0, 0 }, CountsOn(report, 2));
    }

    // -------------------------------------------------------------------- flow: range and empty

    [Fact]
    public async Task GetStageFlow_Range_AtMost180DaysInclusive()
    {
        var world = Seed();

        var ok = await BuildService().GetStageFlow(world.JobId, D(0), D(179));
        Assert.Equal(D(0), ok.From);
        Assert.Equal(D(179), ok.To);

        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().GetStageFlow(world.JobId, D(0), D(180)));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().GetStageFlow(world.JobId, D(3), D(2)));
    }

    [Fact]
    public async Task GetStageFlow_FullRange_HasOneEntryPerDay()
    {
        var world = Seed();
        SeedFiller(world, 5, day: 0);

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(179));

        Assert.Equal(180, report.Days.Count);
        Assert.Equal(D(0), report.Days[0].Date);
        Assert.Equal(D(179), report.Days[^1].Date);
    }

    [Fact]
    public async Task GetStageFlow_SingleDay_Works()
    {
        var world = Seed();
        SeedFiller(world, 5, day: 0);

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(0));

        Assert.Single(report.Days);
    }

    [Fact]
    public async Task GetStageFlow_JobWithoutTickets_IsSuppressedWithTheStagesListed()
    {
        var world = Seed();

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(10));

        Assert.True(report.IsSuppressed);
        Assert.Equal(0, report.TicketCount);
        Assert.Empty(report.Days);
        Assert.Equal(4, report.Stages.Count);
        Assert.Equal(ReportTypeConstants.Activity, report.ReportType);
    }

    [Fact]
    public async Task GetStageFlow_UnknownJob_IsNotFound()
        => await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().GetStageFlow(Guid.NewGuid(), D(0), D(1)));

    // ------------------------------------------------------------------------- flow: small-N

    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    [InlineData(6, false)]
    public async Task GetStageFlow_SmallN_SuppressesTheDaysBelowFiveTickets_ButAlwaysShowsN(int tickets, bool suppressed)
    {
        var world = Seed();
        SeedFiller(world, tickets, day: 0);

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(2));

        Assert.Equal(tickets, report.TicketCount);
        Assert.Equal(suppressed, report.IsSuppressed);
        Assert.Equal(AnalyticsSuppressionHelper.MinimumSampleSize, report.MinimumSampleSize);
        Assert.Equal(suppressed ? 0 : 3, report.Days.Count);
        Assert.Equal(4, report.Stages.Count);
    }

    [Fact]
    public async Task GetStageFlow_SmallN_CountsTicketsPresentAtAnyPointOfTheRange_NotJustAtTheEnd()
    {
        var world = Seed();
        // Five tickets that were all hired by day 1 still made this a 5-ticket job.
        for (var i = 0; i < 5; i++)
        {
            SeedTicket(world, [new Move(null, world.Applied, At(0)), new Move(world.Applied, world.Hired, At(1))]);
        }

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(3));

        Assert.False(report.IsSuppressed);
        Assert.Equal(5, report.TicketCount);
    }

    // ---------------------------------------------------------------------- permissions (job)

    [Fact]
    public async Task ConfidentialJob_IsNotFoundForACallerWithoutAccess_ForBothReports()
    {
        var world = Seed(confidential: true);
        SeedFiller(world);
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().GetStageFlow(world.JobId, D(0), D(3)));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().GetStageDurations(world.JobId, world.Applied, D(0), D(3)));
    }

    [Fact]
    public async Task ConfidentialJob_IsAvailableWithViewConfidentialJobs_OrARoleOnTheJob()
    {
        var world = Seed(confidential: true);
        SeedFiller(world);

        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics, PermissionConstants.ViewConfidentialJobs);
        Assert.False((await BuildService().GetStageFlow(world.JobId, D(0), D(3))).IsSuppressed);

        var granted = SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);
        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = world.JobId, UserId = granted, JobRole = JobRoleConstants.Interviewer });
            context.SaveChanges();
        }

        Assert.False((await BuildService().GetStageFlow(world.JobId, D(0), D(3))).IsSuppressed);
        Assert.Equal(world.Applied, (await BuildService().GetStageDurations(world.JobId, world.Applied, D(0), D(3))).StageId);
    }

    [Fact]
    public async Task OrdinaryJob_IsAvailableToAnyViewAnalyticsHolder_LikeTheOtherReports()
    {
        var world = Seed();
        SeedFiller(world);
        SignInAsUserWithPermissions(PermissionConstants.ViewAnalytics);

        var report = await BuildService().GetStageFlow(world.JobId, D(0), D(3));

        Assert.Equal(5, report.TicketCount);
    }

    // ------------------------------------------------------------------------------- durations

    [Fact]
    public async Task GetStageDurations_OnePointPerCompletedStay_WithAverageTargetAndNoNames()
    {
        var world = Seed();
        var ids = new List<Guid>
        {
            SeedStay(world, world.Screen, 0, 1),
            SeedStay(world, world.Screen, 0, 2),
            SeedStay(world, world.Screen, 0, 3),
            SeedStay(world, world.Screen, 0, 4),
            SeedStay(world, world.Screen, 0, 6),
        };

        var report = await BuildService().GetStageDurations(world.JobId, world.Screen, D(0), D(30));

        Assert.False(report.IsSuppressed);
        Assert.Equal(5, report.StayCount);
        Assert.Equal(world.Screen, report.StageId);
        Assert.Equal("Screen", report.StageName);
        Assert.Equal(3, report.TargetDays);
        Assert.Equal(3.2, report.AverageDays);
        Assert.Equal(new[] { 1.0, 2.0, 3.0, 4.0, 6.0 }, report.Points.Select(x => x.DaysInStage));
        Assert.Equal(new[] { D(1), D(2), D(3), D(4), D(6) }, report.Points.Select(x => x.ExitDate));
        Assert.Equal(ids, report.Points.Select(x => x.TicketId));
        Assert.All(report.Points, x => Assert.Null(x.RollingAverageDays)); // fewer than 10 points: no rolling value yet
        Assert.Equal(10, report.RollingWindow);
    }

    [Fact]
    public async Task GetStageDurations_RollingAverage_IsTheMeanOfTheLast10Points_StartingAtThe10th()
    {
        var world = Seed();
        for (var i = 1; i <= 12; i++)
        {
            SeedStay(world, world.Screen, 0, i); // durations 1..12, leaving in that order
        }

        var report = await BuildService().GetStageDurations(world.JobId, world.Screen, D(0), D(40));

        Assert.Equal(12, report.StayCount);
        Assert.Equal(6.5, report.AverageDays);
        Assert.All(report.Points.Take(9), x => Assert.Null(x.RollingAverageDays));
        Assert.Equal(5.5, report.Points[9].RollingAverageDays);  // mean(1..10)
        Assert.Equal(6.5, report.Points[10].RollingAverageDays); // mean(2..11)
        Assert.Equal(7.5, report.Points[11].RollingAverageDays); // mean(3..12)
    }

    [Fact]
    public void RollingAverage_Helper_HandlesShortAndExactWindows()
    {
        Assert.Empty(StageFlowReplay.RollingAverage([]));
        Assert.All(StageFlowReplay.RollingAverage([1, 2, 3]), x => Assert.Null(x));
        Assert.Equal(new double?[] { null, 1.5, 2.5 }, StageFlowReplay.RollingAverage([1, 2, 3], window: 2));
        Assert.Equal(5.5, StageFlowReplay.RollingAverage(Enumerable.Range(1, 10).Select(x => (double)x).ToList())[9]);
    }

    [Fact]
    public async Task GetStageDurations_OpenStays_AreExcluded()
    {
        var world = Seed();
        for (var i = 1; i <= 5; i++)
        {
            SeedStay(world, world.Screen, 0, i);
        }

        // Still in Screen (open stay) and one that entered Screen but is now in Applied... no: two more still sitting in Screen.
        SeedTicket(world, [new Move(null, world.Screen, At(0))]);
        SeedTicket(world, [new Move(null, world.Applied, At(0)), new Move(world.Applied, world.Screen, At(2))]);

        var report = await BuildService().GetStageDurations(world.JobId, world.Screen, D(0), D(30));

        Assert.Equal(5, report.StayCount);
        Assert.Equal(3.0, report.AverageDays);
    }

    [Fact]
    public async Task GetStageDurations_BackAndForth_GivesOnePointForEachStay()
    {
        var world = Seed();
        for (var i = 0; i < 4; i++)
        {
            SeedStay(world, world.Screen, 0, 2);
        }

        // Screen day 0-1 (1 day), interview day 1-2, screen again day 2-5 (3 days).
        var bounced = SeedTicket(world,
        [
            new Move(null, world.Screen, At(0, 0)),
            new Move(world.Screen, world.Interview, At(1, 0)),
            new Move(world.Interview, world.Screen, At(2, 0)),
            new Move(world.Screen, world.Hired, At(5, 0)),
        ]);

        var report = await BuildService().GetStageDurations(world.JobId, world.Screen, D(0), D(30));

        Assert.Equal(6, report.StayCount);
        Assert.Equal(new[] { 1.0, 3.0 }, report.Points.Where(x => x.TicketId == bounced).Select(x => x.DaysInStage).OrderBy(x => x));
    }

    [Fact]
    public async Task GetStageDurations_PlacesAStayByItsExitDate_AndKeepsLongRunningOnes()
    {
        var world = Seed();
        for (var i = 0; i < 5; i++)
        {
            SeedStay(world, world.Screen, -30, 32); // entered 30 days before the range, left on day 2
        }

        SeedStay(world, world.Screen, -10, 5);       // left day -5: before the range
        SeedStay(world, world.Screen, 10, 5);        // left day 15: after the range

        var report = await BuildService().GetStageDurations(world.JobId, world.Screen, D(0), D(10));

        Assert.Equal(5, report.StayCount);
        Assert.All(report.Points, x => Assert.Equal(32.0, x.DaysInStage));
        Assert.All(report.Points, x => Assert.Equal(D(2), x.ExitDate));
    }

    [Fact]
    public async Task GetStageDurations_SkipRows_AreNotStays()
    {
        var world = Seed();
        for (var i = 0; i < 5; i++)
        {
            SeedTicket(world,
            [
                new Move(null, world.Applied, At(0)),
                new Move(world.Applied, world.Screen, At(1), Skipped: true), // jumped over Screen
                new Move(world.Applied, world.Interview, At(1)),
                new Move(world.Interview, world.Hired, At(3)),
            ]);
        }

        var screen = await BuildService().GetStageDurations(world.JobId, world.Screen, D(0), D(10));
        var interview = await BuildService().GetStageDurations(world.JobId, world.Interview, D(0), D(10));

        Assert.Equal(0, screen.StayCount);
        Assert.Equal(5, interview.StayCount);
        Assert.Equal(2.0, interview.AverageDays);
    }

    [Fact]
    public async Task GetStageDurations_ExcludesDeletedTicketsAndOtherJobs()
    {
        var world = Seed();
        var otherJob = SeedJob(world);
        for (var i = 1; i <= 5; i++)
        {
            SeedStay(world, world.Screen, 0, i);
        }

        SeedTicket(world, [new Move(null, world.Screen, At(0)), new Move(world.Screen, world.Hired, At(9))], deleted: true);
        SeedStay(world, world.Screen, 0, 20, otherJob);

        var report = await BuildService().GetStageDurations(world.JobId, world.Screen, D(0), D(30));

        Assert.Equal(5, report.StayCount);
        Assert.Equal(3.0, report.AverageDays);
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public async Task GetStageDurations_SmallN_SuppressesPointsAndAverage_ButKeepsNAndTarget(int stays, bool suppressed)
    {
        var world = Seed();
        for (var i = 1; i <= stays; i++)
        {
            SeedStay(world, world.Screen, 0, i);
        }

        var report = await BuildService().GetStageDurations(world.JobId, world.Screen, D(0), D(30));

        Assert.Equal(stays, report.StayCount);
        Assert.Equal(suppressed, report.IsSuppressed);
        Assert.Equal(suppressed, report.Points.Count == 0);
        Assert.Equal(suppressed, report.AverageDays == null);
        Assert.Equal(3, report.TargetDays);
        Assert.Equal(5, report.MinimumSampleSize);
    }

    [Fact]
    public async Task GetStageDurations_StageWithoutTarget_HasNullTargetDays()
    {
        var world = Seed();

        var report = await BuildService().GetStageDurations(world.JobId, world.Hired, D(0), D(30));

        Assert.Null(report.TargetDays);
        Assert.True(report.IsSuppressed);
        Assert.Equal(0, report.StayCount);
    }

    [Fact]
    public async Task GetStageDurations_StageOfAnotherPipeline_OrUnknown_IsNotFound()
    {
        var world = Seed();
        var other = Seed();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().GetStageDurations(world.JobId, other.Screen, D(0), D(3)));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().GetStageDurations(world.JobId, Guid.NewGuid(), D(0), D(3)));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().GetStageDurations(Guid.NewGuid(), world.Screen, D(0), D(3)));
    }

    [Fact]
    public async Task GetStageDurations_Range_AtMost180DaysInclusive()
    {
        var world = Seed();

        await BuildService().GetStageDurations(world.JobId, world.Screen, D(0), D(179));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().GetStageDurations(world.JobId, world.Screen, D(0), D(180)));
        await Assert.ThrowsAsync<RequestValidationException>(() => BuildService().GetStageDurations(world.JobId, world.Screen, D(3), D(2)));
    }

    // -------------------------------------------------------------------------------- guardrails

    [Fact]
    public void StageDurationPoint_CarriesNoCandidateNameOrIdentity_OnlyTheTicketId()
    {
        var properties = typeof(StageDurationPointModel).GetProperties().Select(x => x.Name).OrderBy(x => x).ToList();

        Assert.Equal(new[] { "DaysInStage", "ExitDate", "RollingAverageDays", "TicketId" }, properties);
    }

    [Fact]
    public void StartOfDayUtc_IsUtcMidnight_NpgsqlRejectsUnspecifiedKinds()
    {
        var start = StageFlowReplay.StartOfDayUtc(new DateOnly(2026, 3, 5));

        Assert.Equal(DateTimeKind.Utc, start.Kind);
        Assert.Equal(new DateTime(2026, 3, 5, 0, 0, 0, DateTimeKind.Utc), start);
    }

    [Fact]
    public void AnalyticsService_HasNoDependencyOnTheDemographicContext()
    {
        var parameterTypes = typeof(AnalyticsService).GetConstructors().Single().GetParameters().Select(x => x.ParameterType);

        Assert.DoesNotContain(parameterTypes, x => x.Name?.Contains("Demographic", StringComparison.OrdinalIgnoreCase) == true);
    }
}
