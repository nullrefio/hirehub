using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Desk.Models;
using Nullref.HireHub.Services.Core.Features.Queue.Models;
using Nullref.HireHub.Services.Core.Features.Queue.Services;
using Nullref.HireHub.Services.Core.Features.Wallboard.Services;
using Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

namespace Nullref.HireHub.Services.Core.Tests.Features.Wallboard;

/// <summary>
/// Chunk 63e: the wallboard. The clock is the board-signals one: Wednesday 2026-09-30 12:00 UTC, so the week started Monday 2026-09-28 and "today" started at 2026-09-30 00:00 UTC. The four weekly numbers (first entry only, week
/// edges, today), the credit rule (assigned recruiter, otherwise the job's), the leaderboard, the lists, candidate names off by default and shown only when the company allows it AND the caller may read candidates, confidential
/// jobs, and the queue counts passed through.
/// </summary>
public class WallboardServiceTests : RecruiterMobileTestBase
{
    private static readonly PermissionConstants[] ViewerPermissions = [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard];

    private static DateTime Utc(int month, int day, int hour = 0, int minute = 0) => new(2026, month, day, hour, minute, 0, DateTimeKind.Utc);

    private int _ordinal = 100;

    private sealed class StubQueues(List<QueueCountModel> items) : IQueueService
    {
        public List<bool> Mine { get; } = [];

        public int KioskCalls { get; private set; }

        public Task<List<QueueCountModel>> GetKioskCounts()
        {
            KioskCalls++;
            return Task.FromResult(items);
        }

        public Task<QueueCountsModel> GetCounts(bool mine = false, Guid? clientId = null)
        {
            Mine.Add(mine);
            return Task.FromResult(new QueueCountsModel { Mine = mine, Items = items });
        }

        public Task<PaginatedResponseModel<QueueItemModel>> List(QueueKindConstants kind, QueueListQueryModel query) => throw new NotSupportedException();
        public Task<PaginatedResponseModel<QueueItemModel>> ListSavedView(Guid savedViewId, QueueListQueryModel query) => throw new NotSupportedException();
    }

    private StubQueues _queues = new([new QueueCountModel { Kind = QueueKindConstants.AwaitingClient, Count = 3 }]);

    private WallboardService Wallboard() => GetService<WallboardService>(GetJobAuthorizationService(), BuildUserAccounts(), _queues);

    private Guid AddStage(World world, string name, StageMilestoneConstants milestone)
    {
        using var context = OpenTenantContext();
        var stage = new TenantEntity.PipelineStage { PipelineId = world.PipelineId, Name = name, Ordinal = _ordinal++, Kind = StageKindConstants.Active, Milestone = milestone };
        context.PipelineStage.Add(stage);
        context.SaveChanges();
        return stage.Id;
    }

    private Guid EnterAt(World world, Guid stage, DateTime at, Guid? jobId = null, Guid? assignedTo = null, Guid? candidateId = null)
    {
        var ticket = SeedTicketAt(world, at.AddDays(-30), jobId: jobId, assignedTo: assignedTo, candidateId: candidateId);
        Move(ticket, null, stage, at);
        return ticket;
    }

    private void Move(Guid ticketId, Guid? from, Guid to, DateTime at)
    {
        using var context = OpenTenantContext();
        context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition { TicketId = ticketId, FromStageId = from, ToStageId = to, OccurredAt = at });
        context.SaveChanges();
    }

    private Guid AnotherStaffMember(Guid viewer, string first, string last)
    {
        var id = SignInAsUserWithPermissions(ViewerPermissions);
        using (var context = OpenTenantContext())
        {
            var user = context.UserAccount.Single(x => x.UserId == id);
            user.FirstName = first;
            user.LastName = last;
            context.SaveChanges();
        }

        SignInAs(viewer);
        return id;
    }

    private void CompanyShowsNames(bool on)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
            context.Company.Add(new TenantEntity.Company { Name = "Acme", WallboardShowsNames = on });
        else
            company.WallboardShowsNames = on;
        context.SaveChanges();
    }

    [Fact]
    public async Task AnEmptyTenant_GivesZeroTotals_NoRows_AndTheQueueCounts()
    {
        SignInAsUserWithPermissions(ViewerPermissions);

        var board = await Wallboard().GetAt(Now);

        Assert.Equal(new DateOnly(2026, 9, 30), board.Today);
        Assert.Equal(new DateOnly(2026, 9, 28), board.WeekStartsOn);
        Assert.Equal(
            [DeskMetricConstants.Submittals, DeskMetricConstants.Interviews, DeskMetricConstants.Offers, DeskMetricConstants.Starts],
            board.Totals.Select(x => x.Metric));
        Assert.All(board.Totals, x => Assert.Equal(0, x.ThisWeek));
        Assert.Equal(0, board.SubmittalsToday);
        Assert.Empty(board.Leaderboard);
        Assert.Empty(board.Starts);
        Assert.Empty(board.Submittals);
        Assert.Equal(QueueKindConstants.AwaitingClient, Assert.Single(board.Queues).Kind);
        Assert.Equal([false], _queues.Mine);
    }

    [Fact]
    public async Task Counts_TheFirstEntryOfEachTicketInThisWeekOnly_AndTodaysSubmittals()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(ViewerPermissions);
        var submitted = AddStage(world, "Sent to client", StageMilestoneConstants.ClientSubmitted);
        var hired = AddStage(world, "Placed", StageMilestoneConstants.Hired);
        EnterAt(world, submitted, Utc(9, 30, 8));          // today
        EnterAt(world, submitted, Utc(9, 29, 8));          // earlier this week
        EnterAt(world, submitted, Utc(9, 27, 23, 59));     // last week
        var again = EnterAt(world, submitted, Utc(9, 22, 8));
        Move(again, submitted, submitted, Utc(9, 30, 9));  // re-entering does not count as new
        EnterAt(world, hired, Utc(9, 28));                 // the very start of the week counts

        var board = await Wallboard().GetAt(Now);

        Assert.Equal(2, board.Totals.Single(x => x.Metric == DeskMetricConstants.Submittals).ThisWeek);
        Assert.Equal(1, board.SubmittalsToday);
        Assert.Equal(1, board.Totals.Single(x => x.Metric == DeskMetricConstants.Starts).ThisWeek);
    }

    [Fact]
    public async Task TheLeaderboard_CreditsTheAssignedRecruiterElseTheJobsRecruiter_AndRanksThem()
    {
        var world = SeedWorld();
        var viewer = SignInAsUserWithPermissions(ViewerPermissions);
        var ann = AnotherStaffMember(viewer, "Ann", "Lee");
        var bo = AnotherStaffMember(viewer, "Bo", "Kim");
        SetRecruiter(world.JobId, bo);
        var submitted = AddStage(world, "Sent to client", StageMilestoneConstants.ClientSubmitted);
        var hired = AddStage(world, "Placed", StageMilestoneConstants.Hired);
        EnterAt(world, submitted, Utc(9, 29), assignedTo: ann);
        EnterAt(world, submitted, Utc(9, 29, 1), assignedTo: ann);
        EnterAt(world, submitted, Utc(9, 29, 2));                         // the job's recruiter: Bo
        EnterAt(world, hired, Utc(9, 29, 3));                             // Bo starts one
        EnterAt(world, submitted, Utc(9, 29, 4), assignedTo: viewer);

        var board = await Wallboard().GetAt(Now);

        Assert.Equal(["Bo Kim", "Ann Lee", "Test User"], board.Leaderboard.Select(x => x.Name));
        Assert.Equal([1, 2, 3], board.Leaderboard.Select(x => x.Rank));
        var boRow = board.Leaderboard[0];
        Assert.Equal((1, 1), (boRow.Starts, boRow.Submittals));
        Assert.Equal(2, board.Leaderboard[1].Submittals);
    }

    [Fact]
    public async Task ATicketWithNoRecruiter_IsCountedInTheTotalsButNotOnTheLeaderboard()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(ViewerPermissions);
        SetRecruiter(world.JobId, null);
        var submitted = AddStage(world, "Sent to client", StageMilestoneConstants.ClientSubmitted);
        EnterAt(world, submitted, Utc(9, 30, 8));

        var board = await Wallboard().GetAt(Now);

        Assert.Equal(1, board.Totals.Single(x => x.Metric == DeskMetricConstants.Submittals).ThisWeek);
        Assert.Empty(board.Leaderboard);
        Assert.Null(Assert.Single(board.Submittals).RecruiterName);
    }

    [Fact]
    public async Task TheLists_AreNewestFirst_CappedAtTwelve_AndExactInTheCount()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(ViewerPermissions);
        var submitted = AddStage(world, "Sent to client", StageMilestoneConstants.ClientSubmitted);
        for (var i = 0; i < 15; i++)
            EnterAt(world, submitted, Utc(9, 30, 0, i + 1));

        var board = await Wallboard().GetAt(Now);

        Assert.Equal(15, board.SubmittalsToday);
        Assert.Equal(WallboardService.ListSize, board.Submittals.Count);
        Assert.True(board.Submittals.SequenceEqual(board.Submittals.OrderByDescending(x => x.At)));
        Assert.Equal(Utc(9, 30, 0, 15), board.Submittals[0].At);
        Assert.All(board.Submittals, x => Assert.Equal("Staff Nurse", x.JobTitle));
    }

    [Fact]
    public async Task CandidateNames_AreHiddenByDefault()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(ViewerPermissions);
        var hired = AddStage(world, "Placed", StageMilestoneConstants.Hired);
        EnterAt(world, hired, Utc(9, 29), candidateId: SeedCandidateWith("Maria", "Santos"));

        var board = await Wallboard().GetAt(Now);

        Assert.False(board.ShowsNames);
        Assert.Null(Assert.Single(board.Starts).CandidateName);
    }

    [Fact]
    public async Task CandidateNames_ShowAsFirstNameAndInitial_WhenTheCompanyAllowsIt_AndTheCallerMayReadCandidates()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(ViewerPermissions);
        CompanyShowsNames(true);
        var hired = AddStage(world, "Placed", StageMilestoneConstants.Hired);
        EnterAt(world, hired, Utc(9, 29), candidateId: SeedCandidateWith("Maria", "Santos"));

        var board = await Wallboard().GetAt(Now);

        Assert.True(board.ShowsNames);
        Assert.Equal("Maria S.", Assert.Single(board.Starts).CandidateName);
    }

    [Fact]
    public async Task CandidateNames_StayHidden_ForACallerWhoCannotReadCandidates_EvenWhenTheCompanyAllowsThem()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        CompanyShowsNames(true);
        var hired = AddStage(world, "Placed", StageMilestoneConstants.Hired);
        EnterAt(world, hired, Utc(9, 29), candidateId: SeedCandidateWith("Maria", "Santos"));

        var board = await Wallboard().GetAt(Now);

        Assert.False(board.ShowsNames);
        Assert.Null(Assert.Single(board.Starts).CandidateName);
    }

    [Fact]
    public async Task AConfidentialJob_IsLeftOutForSomeoneWhoMayNotSeeIt()
    {
        var world = SeedWorld();
        var viewer = SignInAsUserWithPermissions(ViewerPermissions);
        var secret = SeedJob(world, confidential: true, title: "Secret");
        var submitted = AddStage(world, "Sent to client", StageMilestoneConstants.ClientSubmitted);
        EnterAt(world, submitted, Utc(9, 29), jobId: secret);
        EnterAt(world, submitted, Utc(9, 29, 1));

        var board = await Wallboard().GetAt(Now);

        Assert.Equal(1, board.Totals.Single(x => x.Metric == DeskMetricConstants.Submittals).ThisWeek);
        Assert.DoesNotContain(board.Submittals, x => x.JobTitle == "Secret");

        Grant(viewer, secret, JobRoleConstants.Recruiter);

        Assert.Equal(2, (await Wallboard().GetAt(Now)).Totals.Single(x => x.Metric == DeskMetricConstants.Submittals).ThisWeek);
    }

    [Fact]
    public async Task TheWeekStartsInTheScreensTimeZone()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(ViewerPermissions);
        var submitted = AddStage(world, "Sent to client", StageMilestoneConstants.ClientSubmitted);
        EnterAt(world, submitted, Utc(9, 28, 3));   // Sunday evening in Chicago, Monday 03:00 UTC

        var utc = await Wallboard().GetAt(Now);
        var chicago = await Wallboard().GetAt(Now, "America/Chicago");

        Assert.Equal(1, utc.Totals.Single(x => x.Metric == DeskMetricConstants.Submittals).ThisWeek);
        Assert.Equal(0, chicago.Totals.Single(x => x.Metric == DeskMetricConstants.Submittals).ThisWeek);
    }

    // ---- Kiosk (no signed-in user) ----

    [Fact]
    public async Task Kiosk_GivesTheSameNumbersAsTheStaffWallboard_ForPublicData()
    {
        var world = SeedWorld();
        var viewer = SignInAsUserWithPermissions(ViewerPermissions);
        var ann = AnotherStaffMember(viewer, "Ann", "Lee");
        SetRecruiter(world.JobId, ann);
        var submitted = AddStage(world, "Sent to client", StageMilestoneConstants.ClientSubmitted);
        var hired = AddStage(world, "Placed", StageMilestoneConstants.Hired);
        EnterAt(world, submitted, Utc(9, 30, 8));
        EnterAt(world, submitted, Utc(9, 29, 8));
        EnterAt(world, hired, Utc(9, 29));

        var staff = await Wallboard().GetAt(Now);
        var kiosk = await Wallboard().GetForKioskAt(Now);

        Assert.Equal(staff.Totals.Select(x => (x.Metric, x.ThisWeek)), kiosk.Totals.Select(x => (x.Metric, x.ThisWeek)));
        Assert.Equal(staff.SubmittalsToday, kiosk.SubmittalsToday);
        Assert.Equal(staff.Leaderboard.Select(x => (x.Name, x.Starts, x.Submittals)), kiosk.Leaderboard.Select(x => (x.Name, x.Starts, x.Submittals)));
        Assert.Equal(staff.Starts.Select(x => (x.At, x.JobTitle, x.RecruiterName)), kiosk.Starts.Select(x => (x.At, x.JobTitle, x.RecruiterName)));
        Assert.Equal(staff.WeekStartsOn, kiosk.WeekStartsOn);
        Assert.Equal(staff.Today, kiosk.Today);
    }

    [Fact]
    public async Task Kiosk_NeverCountsAConfidentialJob_EvenWhenAStaffViewerMay()
    {
        var world = SeedWorld();
        var viewer = SignInAsUserWithPermissions(ViewerPermissions);
        var secret = SeedJob(world, confidential: true, title: "Secret");
        var submitted = AddStage(world, "Sent to client", StageMilestoneConstants.ClientSubmitted);
        EnterAt(world, submitted, Utc(9, 29), jobId: secret);
        EnterAt(world, submitted, Utc(9, 29, 1));
        Grant(viewer, secret, JobRoleConstants.Recruiter);

        var staff = await Wallboard().GetAt(Now);
        var kiosk = await Wallboard().GetForKioskAt(Now);

        Assert.Equal(2, staff.Totals.Single(x => x.Metric == DeskMetricConstants.Submittals).ThisWeek);
        Assert.Equal(1, kiosk.Totals.Single(x => x.Metric == DeskMetricConstants.Submittals).ThisWeek);
        Assert.DoesNotContain(kiosk.Submittals, x => x.JobTitle == "Secret");
    }

    [Fact]
    public async Task Kiosk_HidesCandidateNamesByDefault_AndShowsThemOnlyWhenTheCompanySwitchIsOn()
    {
        var world = SeedWorld();
        var hired = AddStage(world, "Placed", StageMilestoneConstants.Hired);
        EnterAt(world, hired, Utc(9, 29), candidateId: SeedCandidateWith("Maria", "Santos"));

        var off = await Wallboard().GetForKioskAt(Now);
        Assert.False(off.ShowsNames);
        Assert.Null(Assert.Single(off.Starts).CandidateName);

        CompanyShowsNames(true);

        var on = await Wallboard().GetForKioskAt(Now);
        Assert.True(on.ShowsNames);
        Assert.Equal("Maria S.", Assert.Single(on.Starts).CandidateName);
    }

    [Fact]
    public async Task Kiosk_TakesItsQueueCountsFromTheKioskScope_NotFromAnyUsersQueues()
    {
        SeedWorld();

        var board = await Wallboard().GetForKioskAt(Now);

        Assert.Equal(QueueKindConstants.AwaitingClient, Assert.Single(board.Queues).Kind);
        Assert.Equal(1, _queues.KioskCalls);
        Assert.Empty(_queues.Mine);
    }
}
