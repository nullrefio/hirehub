using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Features.Desk.Models;
using Nullref.HireHub.Services.Core.Features.Desk.Services;
using Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

namespace Nullref.HireHub.Services.Core.Tests.Features.Desk;

/// <summary>
/// Chunk 55a: My Desk. The clock is the board-signals one: Wednesday 2026-09-30 12:00 UTC, so the current week is Monday 2026-09-28 and the twelve weeks start on Monday 2026-07-13.
/// The four numbers (first entry only, the milestone mapping, skipped rows, week edges, time zone, the vs-last-week comparison), whose tickets are "mine", visibility, the to-do assembly,
/// the hiring-manager and no-ViewCandidates variants, the ending-soon lines and the credentials tile.
/// </summary>
public class DeskServiceTests : RecruiterMobileTestBase
{
    private static readonly PermissionConstants[] RecruiterPermissions =
        [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage];

    private static readonly DateOnly Today = DateOnly.FromDateTime(Now);

    private static DateTime Utc(int month, int day, int hour = 0, int minute = 0) => new(2026, month, day, hour, minute, 0, DateTimeKind.Utc);

    private int _ordinal = 100;

    private DeskService Desk()
        => GetService<DeskService>(GetJobAuthorizationService(), BuildUserAccounts(), BuildToday(), GetService<CredentialExpiryRadarService>(GetJobAuthorizationService()));

    private (World World, Guid Me) RecruiterOnJob(params PermissionConstants[] permissions)
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(permissions.Length == 0 ? RecruiterPermissions : permissions);
        SetRecruiter(world.JobId, me);
        return (world, me);
    }

    private Guid AddStage(World world, string name, StageMilestoneConstants milestone, StageKindConstants kind = StageKindConstants.Active)
    {
        using var context = OpenTenantContext();
        var stage = new TenantEntity.PipelineStage { PipelineId = world.PipelineId, Name = name, Ordinal = _ordinal++, Kind = kind, Milestone = milestone };
        context.PipelineStage.Add(stage);
        context.SaveChanges();
        return stage.Id;
    }

    private void Move(Guid ticketId, Guid? from, Guid to, DateTime at, bool skipped = false)
    {
        using var context = OpenTenantContext();
        context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition { TicketId = ticketId, FromStageId = from, ToStageId = to, OccurredAt = at, WasSkipped = skipped });
        context.SaveChanges();
    }

    /// <summary>A new ticket on the job whose first and only move is into <paramref name="stage"/> at <paramref name="at"/>.</summary>
    private Guid EnterAt(World world, Guid stage, DateTime at, Guid? jobId = null, Guid? assignedTo = null)
    {
        var ticket = SeedTicketAt(world, at.AddDays(-30), jobId: jobId, assignedTo: assignedTo);
        Move(ticket, null, stage, at);
        return ticket;
    }

    private static DeskMetricModel Metric(DeskModel desk, DeskMetricConstants metric) => desk.Metrics.Single(x => x.Metric == metric);

    private static int Total(DeskMetricModel metric) => metric.Weeks.Sum(w => w.Count);

    // ---------- an empty tenant ----------

    [Fact]
    public async Task AnEmptyTenant_GivesFourZeroTiles_TheCredentialsTile_AndEmptyTodoGroups()
    {
        SignInAsUserWithPermissions(RecruiterPermissions);

        var desk = await Desk().GetMineAt(Now);

        Assert.Equal(Today, desk.Today);
        Assert.Equal(new DateOnly(2026, 9, 28), desk.WeekStartsOn);
        Assert.False(desk.IsHiringManagerMode);
        Assert.Equal(
            [DeskMetricConstants.Submittals, DeskMetricConstants.Interviews, DeskMetricConstants.Offers, DeskMetricConstants.Starts],
            desk.Metrics.Select(x => x.Metric));
        Assert.All(desk.Metrics, m =>
        {
            Assert.Equal(0, m.ThisWeek);
            Assert.Equal(0, m.LastWeek);
            Assert.Equal(DeskTrendConstants.Level, m.Trend);
            Assert.Equal(12, m.Weeks.Count);
            Assert.Equal(0, Total(m));
        });
        Assert.NotNull(desk.Credentials);
        Assert.Equal(0, desk.Credentials!.ExpiringSoon);
        Assert.Equal(0, desk.Credentials.AlreadyExpired);
        Assert.Equal(30, desk.Credentials.Days);
        Assert.Equal(
            [DeskTodoKindConstants.Stalled, DeskTodoKindConstants.ScorecardOwed, DeskTodoKindConstants.UnreadMessage, DeskTodoKindConstants.EndingSoon, DeskTodoKindConstants.AwaitingClient],
            desk.Todo.Select(x => x.Kind));
        Assert.All(desk.Todo, g =>
        {
            Assert.Equal(0, g.Total);
            Assert.Empty(g.Items);
        });
        Assert.Equal(0, desk.TodoTotal);
    }

    // ---------- the numbers ----------

    [Fact]
    public async Task ACandidateIsCountedAtTheirFirstEntryOnly_NotAgainWhenTheyMoveBackAndForth()
    {
        var (world, _) = RecruiterOnJob();
        var screen = AddStage(world, "Screen", StageMilestoneConstants.Screen);
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview);
        var ticket = SeedTicketAt(world, Now.AddDays(-40));
        Move(ticket, null, screen, Now.AddDays(-30));
        Move(ticket, screen, interview, Utc(9, 22, 10));      // last week: the first entry
        Move(ticket, interview, screen, Utc(9, 23, 10));
        Move(ticket, screen, interview, Utc(9, 29, 10));      // this week: back again, not new

        var metric = Metric(await Desk().GetMineAt(Now), DeskMetricConstants.Interviews);

        Assert.Equal(0, metric.ThisWeek);
        Assert.Equal(1, metric.LastWeek);
        Assert.Equal(1, Total(metric));
        Assert.Equal(1, metric.Weeks[10].Count);
    }

    [Fact]
    public async Task ACandidateWhoFirstReachedThePointBeforeTheTwelveWeeks_IsNotCountedWhenTheyReturn()
    {
        var (world, _) = RecruiterOnJob();
        var screen = AddStage(world, "Screen", StageMilestoneConstants.Screen);
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview);
        var ticket = SeedTicketAt(world, Now.AddDays(-150));
        Move(ticket, null, interview, Utc(6, 10, 9));          // before the window
        Move(ticket, interview, screen, Utc(7, 20, 9));
        Move(ticket, screen, interview, Utc(9, 29, 9));        // back this week

        var desk = await Desk().GetMineAt(Now);

        Assert.Equal(0, Total(Metric(desk, DeskMetricConstants.Interviews)));
        Assert.Equal(0, Total(Metric(desk, DeskMetricConstants.Submittals)));
    }

    [Fact]
    public async Task EachNumberCountsItsOwnMilestones_AtTheFirstEntryIntoThem()
    {
        var (world, _) = RecruiterOnJob();
        var screen = AddStage(world, "Screen", StageMilestoneConstants.Screen);
        var assessment = AddStage(world, "Credential check", StageMilestoneConstants.Assessment);
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview);
        var onsite = AddStage(world, "Final interview", StageMilestoneConstants.Onsite);
        var offer = AddStage(world, "Offer", StageMilestoneConstants.Offer);
        var hired = AddStage(world, "Placed", StageMilestoneConstants.Hired, StageKindConstants.Hired);
        var ticket = SeedTicketAt(world, Now.AddDays(-80));
        Move(ticket, null, screen, Utc(9, 1, 9));                // Screen and Applied count nowhere
        Move(ticket, screen, assessment, Utc(9, 8, 9));          // Tue 8 Sep, week of Mon 7 Sep (index 8)
        Move(ticket, assessment, interview, Utc(9, 15, 9));      // week of Mon 14 Sep (9)
        Move(ticket, interview, onsite, Utc(9, 16, 9));          // a second interview point: still the first Interviews entry is 15 Sep
        Move(ticket, onsite, offer, Utc(9, 22, 9));              // week of Mon 21 Sep (10)
        Move(ticket, offer, hired, Utc(9, 29, 9));               // this week (11)

        var desk = await Desk().GetMineAt(Now);

        var submittals = Metric(desk, DeskMetricConstants.Submittals);
        var interviews = Metric(desk, DeskMetricConstants.Interviews);
        var offers = Metric(desk, DeskMetricConstants.Offers);
        var starts = Metric(desk, DeskMetricConstants.Starts);
        Assert.Equal(1, Total(submittals));
        Assert.Equal(1, submittals.Weeks[8].Count);
        Assert.Equal(1, Total(interviews));
        Assert.Equal(1, interviews.Weeks[9].Count);
        Assert.Equal(1, Total(offers));
        Assert.Equal(1, offers.Weeks[10].Count);
        Assert.Equal(1, Total(starts));
        Assert.Equal(1, starts.ThisWeek);
    }

    [Fact]
    public async Task Submittals_InAPipelineWithASubmittedStage_CountTheSendToTheClient_NotTheCredentialCheck()
    {
        var (world, _) = RecruiterOnJob();
        var screen = AddStage(world, "Screen", StageMilestoneConstants.Screen);
        var assessment = AddStage(world, "Credential check", StageMilestoneConstants.Assessment);
        var submitted = AddStage(world, "Submitted to client", StageMilestoneConstants.ClientSubmitted);
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview);
        var sent = SeedTicketAt(world, Now.AddDays(-30));
        Move(sent, null, screen, Utc(9, 1, 9));
        Move(sent, screen, assessment, Utc(9, 8, 9));
        Move(sent, assessment, submitted, Utc(9, 15, 9));      // week of Mon 14 Sep (index 9)
        Move(sent, submitted, interview, Utc(9, 22, 9));
        Move(sent, interview, submitted, Utc(9, 23, 9));       // back and forth: still the first entry only
        var notSent = SeedTicketAt(world, Now.AddDays(-30));
        Move(notSent, null, screen, Utc(9, 1, 9));
        Move(notSent, screen, assessment, Utc(9, 9, 9));       // cleared credentials, never sent: nothing here

        var desk = await Desk().GetMineAt(Now);

        var submittals = Metric(desk, DeskMetricConstants.Submittals);
        Assert.Equal(1, Total(submittals));
        Assert.Equal(1, submittals.Weeks[9].Count);
        Assert.Equal(1, Total(Metric(desk, DeskMetricConstants.Interviews)));
    }

    [Fact]
    public async Task AStageThatWasJumpedOver_IsNotAnInterview_ButTheRealMoveStillCounts()
    {
        var (world, _) = RecruiterOnJob();
        var applied = AddStage(world, "Applied", StageMilestoneConstants.Applied);
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview);
        var offer = AddStage(world, "Offer", StageMilestoneConstants.Offer);
        var ticket = SeedTicketAt(world, Now.AddDays(-10));
        Move(ticket, null, applied, Utc(9, 24, 9));
        Move(ticket, applied, interview, Utc(9, 29, 9), skipped: true);   // the synthetic row for the stage the move jumped over
        Move(ticket, applied, offer, Utc(9, 29, 9));

        var desk = await Desk().GetMineAt(Now);

        Assert.Equal(0, Total(Metric(desk, DeskMetricConstants.Interviews)));
        Assert.Equal(1, Metric(desk, DeskMetricConstants.Offers).ThisWeek);
        Assert.Equal(1, Metric(desk, DeskMetricConstants.Submittals).ThisWeek);
    }

    [Fact]
    public async Task WeekEdges_AMomentOnTheMondayMidnightIsTheNewWeek_AndTheInstantBeforeIsTheOldOne()
    {
        var (world, _) = RecruiterOnJob();
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview);
        EnterAt(world, interview, Utc(9, 28));                       // first instant of this week
        EnterAt(world, interview, Utc(9, 28).AddTicks(-1));          // last instant of last week
        EnterAt(world, interview, Utc(7, 13));                       // first instant of the oldest week
        EnterAt(world, interview, Utc(7, 13).AddTicks(-1));          // just before the window

        var metric = Metric(await Desk().GetMineAt(Now), DeskMetricConstants.Interviews);

        Assert.Equal(1, metric.Weeks[11].Count);
        Assert.Equal(1, metric.Weeks[10].Count);
        Assert.Equal(1, metric.Weeks[0].Count);
        Assert.Equal(3, Total(metric));
    }

    [Fact]
    public async Task TheTimeZone_MovesTheWeekEdge()
    {
        var (world, _) = RecruiterOnJob();
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview);
        EnterAt(world, interview, Utc(9, 28, 3));   // Monday 03:00 UTC is Sunday 22:00 in Chicago

        var utc = Metric(await Desk().GetMineAt(Now), DeskMetricConstants.Interviews);
        var chicago = Metric(await Desk().GetMineAt(Now, "America/Chicago"), DeskMetricConstants.Interviews);

        Assert.Equal(1, utc.Weeks[11].Count);
        Assert.Equal(0, chicago.Weeks[11].Count);
        Assert.Equal(1, chicago.Weeks[10].Count);
    }

    [Fact]
    public async Task ThisWeekSoFar_IsComparedWithLastWeekUpToTheSamePoint()
    {
        var (world, _) = RecruiterOnJob();
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview);
        EnterAt(world, interview, Utc(9, 28, 9));
        EnterAt(world, interview, Utc(9, 29, 10));          // this week: 2
        EnterAt(world, interview, Utc(9, 21, 8));           // last week by Wednesday noon: 1
        EnterAt(world, interview, Utc(9, 24, 8));
        EnterAt(world, interview, Utc(9, 25, 8));           // last week in all: 3

        var metric = Metric(await Desk().GetMineAt(Now), DeskMetricConstants.Interviews);

        Assert.Equal(2, metric.ThisWeek);
        Assert.Equal(3, metric.LastWeek);
        Assert.Equal(1, metric.LastWeekToDate);
        Assert.Equal(DeskTrendConstants.Up, metric.Trend);
    }

    [Fact]
    public async Task FewerThisWeekThanLastWeekByNow_IsDown()
    {
        var (world, _) = RecruiterOnJob();
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview);
        EnterAt(world, interview, Utc(9, 21, 8));

        var metric = Metric(await Desk().GetMineAt(Now), DeskMetricConstants.Interviews);

        Assert.Equal(0, metric.ThisWeek);
        Assert.Equal(DeskTrendConstants.Down, metric.Trend);
    }

    // ---------- whose tickets ----------

    [Fact]
    public async Task OnlyMyTicketsAreCounted_AssignedToMe_OnAJobIRunOrCoordinate_NotOthersOrAsAnInterviewer()
    {
        var (world, me) = RecruiterOnJob();
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview);
        var someoneElse = SeedUser("Olga");
        var otherJob = SeedJob(world, title: "Someone else's");
        SetRecruiter(otherJob, someoneElse);
        var coordinated = SeedJob(world, title: "Coordinated");
        Grant(me, coordinated, JobRoleConstants.Coordinator);
        var interviewed = SeedJob(world, title: "Interviewed");
        Grant(me, interviewed, JobRoleConstants.Interviewer);
        var at = Utc(9, 29, 10);

        EnterAt(world, interview, at);                                        // mine: my job
        EnterAt(world, interview, at, jobId: otherJob);                       // not mine
        EnterAt(world, interview, at, jobId: otherJob, assignedTo: me);       // mine: assigned to me
        EnterAt(world, interview, at, jobId: coordinated);                    // mine: I coordinate it
        EnterAt(world, interview, at, jobId: interviewed);                    // not mine: I only interview on it

        var metric = Metric(await Desk().GetMineAt(Now), DeskMetricConstants.Interviews);

        Assert.Equal(3, metric.ThisWeek);
    }

    [Fact]
    public async Task AConfidentialJobIsCounted_OnlyForSomeoneWhoMaySeeIt()
    {
        var (world, me) = RecruiterOnJob();
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview);
        var secret = SeedJob(world, confidential: true, title: "Secret");
        SetRecruiter(secret, me);
        EnterAt(world, interview, Utc(9, 29, 10), jobId: secret);

        Assert.Equal(0, Metric(await Desk().GetMineAt(Now), DeskMetricConstants.Interviews).ThisWeek);

        Grant(me, secret, JobRoleConstants.Recruiter);

        Assert.Equal(1, Metric(await Desk().GetMineAt(Now), DeskMetricConstants.Interviews).ThisWeek);
    }

    // ---------- the to-do list ----------

    [Fact]
    public async Task TheTodoList_AssemblesStalledScorecardsUnreadAndEndingSoon_WithTotals()
    {
        var (world, me) = RecruiterOnJob();
        var stalled = SeedTicketAt(world, Now.AddDays(-20), enteredAt: Now.AddDays(-12));          // Phone screen: target 4 days
        var interviewed = SeedTicketAt(world, Now.AddDays(-5), enteredAt: Now.AddDays(-1));
        var panel = SeedPanel(interviewed, Now.AddDays(-2), [me]);
        var conversation = SeedConversation(interviewed, "ada@example.com", me);
        SeedMessage(conversation, "ada@example.com", null, "Hello, is the role still open?", Now.AddHours(-3));
        var placed = SeedTicketAt(world, Now.AddDays(-90), stageId: world.HiredStageId, enteredAt: Now.AddDays(-80));
        SeedAssignment(placed, Today.AddDays(-70), Today.AddDays(21));

        var desk = await Desk().GetMineAt(Now);

        var stalledGroup = desk.Todo.Single(x => x.Kind == DeskTodoKindConstants.Stalled);
        Assert.Equal(1, stalledGroup.Total);
        var stalledItem = Assert.Single(stalledGroup.Items);
        Assert.Equal(stalled, stalledItem.TicketId);
        Assert.Equal("Ada Lovelace", stalledItem.Title);
        Assert.Equal("Staff Nurse", stalledItem.JobTitle);
        Assert.Equal("Phone screen", stalledItem.StageName);
        Assert.Equal(12, stalledItem.Days);
        Assert.Equal(4, stalledItem.TargetDays);

        var owed = Assert.Single(desk.Todo.Single(x => x.Kind == DeskTodoKindConstants.ScorecardOwed).Items);
        Assert.Equal(panel.PanelId, owed.InterviewPanelId);
        Assert.Equal(interviewed, owed.TicketId);
        Assert.Equal(Now.AddDays(-2).AddHours(1), owed.At);

        var unreadGroup = desk.Todo.Single(x => x.Kind == DeskTodoKindConstants.UnreadMessage);
        Assert.Equal(1, unreadGroup.Total);
        var unread = Assert.Single(unreadGroup.Items);
        Assert.Equal(conversation, unread.ConversationId);
        Assert.Equal(1, unread.Count);

        var endingGroup = desk.Todo.Single(x => x.Kind == DeskTodoKindConstants.EndingSoon);
        Assert.Equal(1, endingGroup.Total);
        var ending = Assert.Single(endingGroup.Items);
        Assert.Equal(placed, ending.TicketId);
        Assert.Equal(Today.AddDays(21), ending.EndsOn);
        Assert.Equal(21, ending.Days);
        Assert.NotNull(ending.AssignmentId);

        Assert.Equal(4, desk.TodoTotal);
    }

    [Fact]
    public async Task AHiringManager_GetsNoStalledOrUnreadLines_ButScorecardsAndTheRest()
    {
        var (world, _) = RecruiterOnJob(PermissionConstants.ViewCandidates);
        SeedTicketAt(world, Now.AddDays(-20), enteredAt: Now.AddDays(-12));

        var desk = await Desk().GetMineAt(Now);

        Assert.True(desk.IsHiringManagerMode);
        Assert.Equal([DeskTodoKindConstants.ScorecardOwed, DeskTodoKindConstants.EndingSoon, DeskTodoKindConstants.AwaitingClient], desk.Todo.Select(x => x.Kind));
        Assert.NotNull(desk.Credentials);
        Assert.Equal(4, desk.Metrics.Count);
    }

    [Fact]
    public async Task WithoutViewCandidates_TheCredentialsTileAndTheEndingSoonAndAwaitingClientGroupsAreAbsent()
    {
        var (world, _) = RecruiterOnJob(PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage);
        var placed = SeedTicketAt(world, Now.AddDays(-90), stageId: world.HiredStageId);
        SeedAssignment(placed, Today.AddDays(-70), Today.AddDays(5));

        var desk = await Desk().GetMineAt(Now);

        Assert.Null(desk.Credentials);
        Assert.Equal([DeskTodoKindConstants.Stalled, DeskTodoKindConstants.ScorecardOwed, DeskTodoKindConstants.UnreadMessage], desk.Todo.Select(x => x.Kind));
        Assert.Equal(0, desk.TodoTotal);
    }

    // ---------- ending soon ----------

    private Guid Placed(World world, string first, int startOffset, int endOffset, AssignmentStatusConstants? stored = null, Guid? jobId = null, Guid? assignedTo = null)
    {
        var candidate = SeedCandidate(first, "Nurse");
        var ticket = SeedTicketAt(world, Now.AddDays(-90), stageId: world.HiredStageId, candidateId: candidate, jobId: jobId, assignedTo: assignedTo);
        return SeedAssignment(ticket, Today.AddDays(startOffset), Today.AddDays(endOffset), stored);
    }

    [Fact]
    public async Task EndingSoon_RunsFromTodayThroughTwentyEightDays_ActiveOnly_SoonestFirst_AndLeavesOutOnesAlreadyFollowedUp()
    {
        var (world, me) = RecruiterOnJob();
        var someoneElse = SeedUser("Olga");
        var otherJob = SeedJob(world, title: "Someone else's");
        SetRecruiter(otherJob, someoneElse);
        Placed(world, "Far", -70, 28);
        Placed(world, "Today", -70, 0);
        Placed(world, "Mid", -70, 9);
        Placed(world, "TooFar", -70, 29);
        Placed(world, "Gone", -90, -1);
        Placed(world, "Early", -70, 10, AssignmentStatusConstants.EndedEarly);
        Placed(world, "Cancelled", -70, 10, AssignmentStatusConstants.Cancelled);
        Placed(world, "Scheduled", 3, 95);
        Placed(world, "NotMine", -70, 5, jobId: otherJob);
        Placed(world, "Mine", -70, 6, jobId: otherJob, assignedTo: me);
        var handled = Placed(world, "Handled", -70, 3);
        using (var context = OpenTenantContext())
        {
            context.AssignmentRedeployOutcome.Add(new TenantEntity.AssignmentRedeployOutcome { AssignmentId = handled, Outcome = RedeployOutcomeConstants.NotInterested, RecordedByUserId = me });
            context.SaveChanges();
        }

        var group = (await Desk().GetMineAt(Now)).Todo.Single(x => x.Kind == DeskTodoKindConstants.EndingSoon);

        Assert.Equal(["Today Nurse", "Mine Nurse", "Mid Nurse", "Far Nurse"], group.Items.Select(x => x.Title));
        Assert.Equal([0, 6, 9, 28], group.Items.Select(x => x.Days));
        Assert.Equal(4, group.Total);
    }

    [Fact]
    public async Task EndingSoon_ListsTenButCountsAll()
    {
        var (world, _) = RecruiterOnJob();
        for (var i = 0; i < 12; i++)
            Placed(world, $"N{i:00}", -70, i);

        var group = (await Desk().GetMineAt(Now)).Todo.Single(x => x.Kind == DeskTodoKindConstants.EndingSoon);

        Assert.Equal(12, group.Total);
        Assert.Equal(DeskService.ItemCap, group.Items.Count);
        Assert.Equal(Enumerable.Range(0, DeskService.ItemCap).Cast<int?>(), group.Items.Select(x => x.Days));
    }

    // ---------- awaiting client (Chunk 58b) ----------

    private Guid Submit(Guid ticketId, SubmittalStatusConstants status, double hoursAgo, Guid? contactId = null)
    {
        using var context = OpenTenantContext();
        var submittal = new TenantEntity.Submittal
        {
            TicketId = ticketId, SubmittedAt = Now.AddHours(-hoursAgo), SubmittedByUserId = Guid.NewGuid(), Status = status, ClientContactId = contactId,
        };
        context.Submittal.Add(submittal);
        context.SaveChanges();
        return submittal.Id;
    }

    [Fact]
    public async Task AwaitingClient_ListsMySubmittalsPastTheWindow_LongestWaitFirst_AndCountsAll()
    {
        var (world, me) = RecruiterOnJob();
        var someoneElse = SeedUser("Olga");
        var otherJob = SeedJob(world, title: "Someone else's");
        SetRecruiter(otherJob, someoneElse);
        Guid Ticket(string first, Guid? jobId = null, Guid? assignedTo = null) => SeedTicketAt(world, Now.AddDays(-20), candidateId: SeedCandidate(first, "Nurse"), jobId: jobId, assignedTo: assignedTo);

        Submit(Ticket("Fresh"), SubmittalStatusConstants.Sent, hoursAgo: 47);                       // inside the window: not a to-do yet
        Submit(Ticket("Edge"), SubmittalStatusConstants.Sent, hoursAgo: 48);                        // exactly 48 h: not yet
        Submit(Ticket("Three"), SubmittalStatusConstants.Sent, hoursAgo: 74);
        Submit(Ticket("Five"), SubmittalStatusConstants.ClientReviewing, hoursAgo: 125);
        Submit(Ticket("Answered"), SubmittalStatusConstants.InterviewRequested, hoursAgo: 300);
        Submit(Ticket("Withdrawn"), SubmittalStatusConstants.Withdrawn, hoursAgo: 300);
        Submit(Ticket("NotMine", otherJob), SubmittalStatusConstants.Sent, hoursAgo: 300);
        Submit(Ticket("Assigned", otherJob, me), SubmittalStatusConstants.Sent, hoursAgo: 52);

        var desk = await Desk().GetMineAt(Now);
        var group = desk.Todo.Single(x => x.Kind == DeskTodoKindConstants.AwaitingClient);

        Assert.Equal(["Five Nurse", "Three Nurse", "Assigned Nurse"], group.Items.Select(x => x.Title));
        Assert.Equal([5, 3, 2], group.Items.Select(x => x.Days));
        Assert.Equal(3, group.Total);
        Assert.All(group.Items, item =>
        {
            Assert.NotNull(item.TicketId);
            Assert.NotNull(item.At);
        });
    }

    [Fact]
    public async Task AwaitingClient_CarriesTheContactsName_AndUsesTheCompanysFeedbackHours()
    {
        var (world, _) = RecruiterOnJob();
        Guid contactId;
        using (var context = OpenTenantContext())
        {
            var client = new TenantEntity.Client { Name = "Mercy" };
            context.Client.Add(client);
            var contact = new TenantEntity.ClientContact { ClientId = client.Id, FirstName = "Jo", LastName = "Ortiz" };
            context.ClientContact.Add(contact);
            context.Company.Add(new TenantEntity.Company { Name = "Acme", SubmittalFeedbackHours = 24 });
            context.SaveChanges();
            contactId = contact.Id;
        }

        Submit(SeedTicketAt(world, Now.AddDays(-20)), SubmittalStatusConstants.Sent, hoursAgo: 30, contactId);

        var group = (await Desk().GetMineAt(Now)).Todo.Single(x => x.Kind == DeskTodoKindConstants.AwaitingClient);

        var item = Assert.Single(group.Items);
        Assert.Equal("Jo Ortiz", item.ContactName);
        Assert.Equal(1, item.Days);
    }

    [Fact]
    public async Task AwaitingClient_LeavesOutAConfidentialJobTheCallerCannotSee()
    {
        var world = SeedWorld(confidentialJob: true);
        var me = SignInAsUserWithPermissions(RecruiterPermissions);
        SetRecruiter(world.JobId, me);
        Submit(SeedTicketAt(world, Now.AddDays(-20)), SubmittalStatusConstants.Sent, hoursAgo: 100);

        var group = (await Desk().GetMineAt(Now)).Todo.Single(x => x.Kind == DeskTodoKindConstants.AwaitingClient);

        Assert.Equal(0, group.Total);
        Assert.Empty(group.Items);
    }

    // ---------- the credentials tile ----------

    private Guid TypeId(string name)
    {
        using var context = OpenTenantContext();
        return context.CredentialType.AsNoTracking().Single(x => x.Name == name).Id;
    }

    private Guid GiveEmail(Guid candidateId, string email)
    {
        using var context = OpenTenantContext();
        context.Candidate.Single(x => x.Id == candidateId).Email = email;
        var party = new TenantEntity.Party { CandidateEmail = email };
        context.Party.Add(party);
        context.SaveChanges();
        return party.Id;
    }

    private void AddCredential(Guid partyId, string type, DateOnly expires)
    {
        using var context = OpenTenantContext();
        context.CandidateCredential.Add(new TenantEntity.CandidateCredential
        {
            PartyId = partyId, CredentialTypeId = TypeId(type), ExpiresOn = expires, Status = CandidateCredentialStatusConstants.Verified,
            DocumentId = Guid.NewGuid(), FileName = "f.pdf", ContentType = "application/pdf",
        });
        context.SaveChanges();
    }

    [Fact]
    public async Task TheCredentialsTile_CountsMyCandidatesExpiringInThirtyDays_AndTheRecentlyExpired_NotOthers()
    {
        var (world, _) = RecruiterOnJob();
        var party = GiveEmail(world.CandidateId, "ada@example.com");
        SeedTicketAt(world, Now.AddDays(-3));
        AddCredential(party, "BLS", Today.AddDays(25));
        AddCredential(party, "TNCC", Today);                    // expires today: still expiring, not expired
        AddCredential(party, "ACLS", Today.AddDays(31));        // on the radar's last week but beyond the tile's thirty days
        AddCredential(party, "PALS", Today.AddDays(-4));        // already expired

        var someoneElse = SeedUser("Olga");
        var otherJob = SeedJob(world, title: "Someone else's");
        SetRecruiter(otherJob, someoneElse);
        var otherCandidate = SeedCandidateWith("Grace", "Hopper", "grace@example.com");
        var otherParty = GiveEmail(otherCandidate, "grace@example.com");
        SeedTicketAt(world, Now.AddDays(-3), jobId: otherJob, candidateId: otherCandidate);
        AddCredential(otherParty, "BLS", Today.AddDays(5));

        var tile = (await Desk().GetMineAt(Now)).Credentials!;

        Assert.Equal(2, tile.ExpiringSoon);
        Assert.Equal(1, tile.AlreadyExpired);
        Assert.Equal(30, tile.Days);
    }

    // ---------- Chunk 62a: the Weekly spread tile ----------

    private void Rate(Guid assignmentId, decimal pay, decimal bill, decimal? hours = 36m, AssignmentRatePeriodConstants period = AssignmentRatePeriodConstants.Hourly)
    {
        using var context = OpenTenantContext();
        var entity = context.Assignment.Single(x => x.Id == assignmentId);
        entity.PayRate = pay;
        entity.BillRate = bill;
        entity.RatePeriod = period;
        entity.GuaranteedHoursPerWeek = hours;
        context.SaveChanges();
    }

    private static readonly PermissionConstants[] RatePermissions = [.. RecruiterPermissions, PermissionConstants.ViewRates];

    [Fact]
    public async Task WithoutViewRates_ThereIsNoSpreadTile()
    {
        var (world, _) = RecruiterOnJob();
        Rate(Placed(world, "Ada", -20, 30), 50m, 70m);

        Assert.Null((await Desk().GetMineAt(Now)).Spread);
    }

    [Fact]
    public async Task WithViewRates_TheTileSumsTheWeeksMarginOfMyAssignments_AndCountsThinAndUnratedOnes()
    {
        var (world, _) = RecruiterOnJob(RatePermissions);
        Rate(Placed(world, "Ada", -20, 30), 50m, 70m);       // 720 a week, strong
        Rate(Placed(world, "Bea", -20, 30), 62m, 70m);       // 288 a week, thin (11%)
        Placed(world, "Cleo", -20, 30);                      // no rates
        Rate(Placed(world, "Dot", 14, 60), 50m, 70m);        // starts after the week
        Rate(Placed(world, "Eve", -90, -10), 50m, 70m);      // over before it
        var someoneElse = SeedUser("Olga");
        var otherJob = SeedJob(world, title: "Someone else's");
        SetRecruiter(otherJob, someoneElse);
        Rate(Placed(world, "Fay", -20, 30, jobId: otherJob), 50m, 70m);   // not mine

        var spread = (await Desk().GetMineAt(Now)).Spread!;

        Assert.Equal(new DateOnly(2026, 9, 28), spread.WeekStartsOn);
        Assert.Equal(new DateOnly(2026, 10, 4), spread.WeekEndsOn);
        Assert.Equal(720m + 288m, spread.MySpread);
        Assert.Equal(2, spread.MyAssignmentCount);
        Assert.Equal(1, spread.MyThinCount);
        Assert.Equal(1, spread.MyAssignmentsWithoutRates);
        Assert.Equal(0.15m, spread.ThinBelow);
        Assert.Null(spread.TeamSpread);
    }

    [Fact]
    public async Task AWeekWhereAnAssignmentStartsOrEnds_IsProRatedByDays()
    {
        var (world, _) = RecruiterOnJob(RatePermissions);
        // The week is Monday 2026-09-28 to Sunday 10-04; today is Wednesday 09-30. Ends on Thursday 10-01: four days.
        Rate(Placed(world, "Ada", -20, 1), 50m, 70m);

        var spread = (await Desk().GetMineAt(Now)).Spread!;

        Assert.Equal(Math.Round(4 * 720m / 7, 2), spread.MySpread);
    }

    [Fact]
    public async Task TheTeamFigure_NeedsViewAnalytics_AndAtLeastFiveAssignments()
    {
        var (world, _) = RecruiterOnJob([.. RatePermissions, PermissionConstants.ViewAnalytics]);
        var someoneElse = SeedUser("Olga");
        var otherJob = SeedJob(world, title: "Someone else's");
        SetRecruiter(otherJob, someoneElse);
        Rate(Placed(world, "Ada", -20, 30), 50m, 70m);
        for (var i = 0; i < 3; i++)
            Rate(Placed(world, "Other" + i, -20, 30, jobId: otherJob), 50m, 70m);

        var four = (await Desk().GetMineAt(Now)).Spread!;
        Assert.Equal(720m, four.MySpread);
        Assert.Null(four.TeamSpread);

        Rate(Placed(world, "Last", -20, 30, jobId: otherJob), 50m, 70m);
        var five = (await Desk().GetMineAt(Now)).Spread!;
        Assert.Equal(720m, five.MySpread);
        Assert.Equal(5 * 720m, five.TeamSpread);
        Assert.Equal(5, five.TeamAssignmentCount);
    }

    [Fact]
    public async Task TheTeamFigureStaysAbsent_WithoutViewAnalytics_EvenWithManyAssignments()
    {
        var (world, _) = RecruiterOnJob(RatePermissions);
        for (var i = 0; i < 6; i++)
            Rate(Placed(world, "Nurse" + i, -20, 30), 50m, 70m);

        var spread = (await Desk().GetMineAt(Now)).Spread!;

        Assert.Equal(6 * 720m, spread.MySpread);
        Assert.Null(spread.TeamSpread);
        Assert.Null(spread.TeamAssignmentCount);
    }

    // ---------- Chunk 64a: the GP booked tile ----------
    // Today is Wednesday 2026-09-30, so the 13 weeks run Monday 2026-09-28 to Sunday 2026-12-27. A 50/70 hourly assignment at 36 hours earns 720 a week.

    [Fact]
    public async Task WithoutViewRates_ThereIsNoBookedGpTile()
    {
        var (world, _) = RecruiterOnJob();
        Rate(Placed(world, "Ada", -20, 30), 50m, 70m);

        Assert.Null((await Desk().GetMineAt(Now)).BookedGp);
    }

    [Fact]
    public async Task TheBookedGpTile_SumsMyAssignmentsAcrossThirteenWeeks_AndTheUpsideOfTheOnesEnding()
    {
        var (world, _) = RecruiterOnJob(RatePermissions);
        Rate(Placed(world, "Ada", -20, 200), 50m, 70m);   // runs the whole horizon: 13 x 720
        Rate(Placed(world, "Bea", -20, 30), 50m, 70m);    // ends Friday 10-30: 33 days, and four weeks of upside
        Rate(Placed(world, "Cleo", -20, 30, stored: AssignmentStatusConstants.Cancelled), 50m, 70m);
        var someoneElse = SeedUser("Olga");
        var otherJob = SeedJob(world, title: "Someone else's");
        SetRecruiter(otherJob, someoneElse);
        Rate(Placed(world, "Fay", -20, 30, jobId: otherJob), 50m, 70m);   // not mine

        var booked = (await Desk().GetMineAt(Now)).BookedGp!;

        Assert.Equal(13, booked.Weeks);
        Assert.Equal(13 * 720m + Math.Round(33 * 720m / 7, 2), booked.MyContracted);
        Assert.Equal(2880m, booked.MyUpside);
        Assert.Equal(2, booked.MyAssignmentCount);
        Assert.Equal(1, booked.MyEndingCount);
        Assert.Null(booked.TeamContracted);
        Assert.Null(booked.ExtensionRate);
    }

    [Fact]
    public async Task TheBookedGpTeamFigure_NeedsViewAnalytics_AndAtLeastFiveAssignments()
    {
        var (world, _) = RecruiterOnJob([.. RatePermissions, PermissionConstants.ViewAnalytics]);
        var someoneElse = SeedUser("Olga");
        var otherJob = SeedJob(world, title: "Someone else's");
        SetRecruiter(otherJob, someoneElse);
        Rate(Placed(world, "Ada", -20, 200), 50m, 70m);
        for (var i = 0; i < 3; i++)
            Rate(Placed(world, "Other" + i, -20, 200, jobId: otherJob), 50m, 70m);

        var four = (await Desk().GetMineAt(Now)).BookedGp!;
        Assert.Equal(13 * 720m, four.MyContracted);
        Assert.Null(four.TeamContracted);

        Rate(Placed(world, "Last", -20, 200, jobId: otherJob), 50m, 70m);
        var five = (await Desk().GetMineAt(Now)).BookedGp!;
        Assert.Equal(13 * 720m, five.MyContracted);
        Assert.Equal(5 * 13 * 720m, five.TeamContracted);
        Assert.Equal(0m, five.TeamUpside);
        Assert.Null(five.TeamExpected);
        Assert.Null(five.ExtensionRate);
    }

    [Fact]
    public async Task TheBookedGpTeamFigure_HasTheExpectedLine_OnceFiveAssignmentsEndedInTheLastYear()
    {
        var (world, _) = RecruiterOnJob([.. RatePermissions, PermissionConstants.ViewAnalytics]);
        for (var i = 0; i < 5; i++)
            Rate(Placed(world, "Ending" + i, -20, 30), 50m, 70m);   // five ending Friday 10-30: 33 days contracted, four weeks of upside each
        var ended = Enumerable.Range(0, 5).Select(i => Placed(world, "Past" + i, -120, -10)).ToList();
        using (var context = OpenTenantContext())
        {
            foreach (var id in ended.Take(2))
                context.AssignmentExtension.Add(new TenantEntity.AssignmentExtension { AssignmentId = id, PreviousEndDate = Today.AddDays(-40), NewEndDate = Today.AddDays(-10), CreatedByUserId = Guid.NewGuid() });
            context.SaveChanges();
        }

        var booked = (await Desk().GetMineAt(Now)).BookedGp!;

        Assert.Equal(0.4m, booked.ExtensionRate);
        var contracted = 5 * Math.Round(33 * 720m / 7, 2);
        Assert.Equal(contracted, booked.TeamContracted);
        Assert.Equal(5 * 2880m, booked.TeamUpside);
        Assert.Equal(contracted + 5 * 2880m * 0.4m, booked.TeamExpected);
    }

    // ---------- weekly targets (Chunk 62b) ----------

    private void AddTarget(Guid? userId, RecruiterTargetMetricConstants metric, decimal perWeek, DateOnly from)
    {
        using var context = OpenTenantContext();
        context.RecruiterTarget.Add(new TenantEntity.RecruiterTarget { UserId = userId, Metric = metric, PerWeek = perWeek, EffectiveFrom = from });
        context.SaveChanges();
    }

    [Fact]
    public async Task WithoutTargets_NoTileCarriesOne_AndTheSpreadTileEither()
    {
        RecruiterOnJob(RatePermissions);

        var desk = await Desk().GetMineAt(Now);

        Assert.All(desk.Metrics, m =>
        {
            Assert.Null(m.Target);
            Assert.False(m.TargetIsPersonal);
        });
        Assert.Null(desk.Spread!.Target);
    }

    [Fact]
    public async Task ATeamDefault_ReachesEveryTileOfItsMetric_AndAPersonalTargetOverridesItForThatMetricOnly()
    {
        var (_, me) = RecruiterOnJob();
        AddTarget(null, RecruiterTargetMetricConstants.Submittals, 10, new DateOnly(2026, 1, 1));
        AddTarget(null, RecruiterTargetMetricConstants.Interviews, 5, new DateOnly(2026, 1, 1));
        AddTarget(me, RecruiterTargetMetricConstants.Interviews, 7, new DateOnly(2026, 9, 1));

        var desk = await Desk().GetMineAt(Now);

        Assert.Equal(10m, Metric(desk, DeskMetricConstants.Submittals).Target);
        Assert.False(Metric(desk, DeskMetricConstants.Submittals).TargetIsPersonal);
        Assert.Equal(7m, Metric(desk, DeskMetricConstants.Interviews).Target);
        Assert.True(Metric(desk, DeskMetricConstants.Interviews).TargetIsPersonal);
        Assert.Null(Metric(desk, DeskMetricConstants.Offers).Target);
        Assert.Null(Metric(desk, DeskMetricConstants.Starts).Target);
    }

    [Fact]
    public async Task ATargetIsInForceFromItsFirstDay_TheLatestRowOnOrBeforeTodayWins_AndALaterRowWaits()
    {
        RecruiterOnJob();
        AddTarget(null, RecruiterTargetMetricConstants.Submittals, 8, new DateOnly(2026, 1, 1));
        AddTarget(null, RecruiterTargetMetricConstants.Submittals, 10, Today);                         // starts today
        AddTarget(null, RecruiterTargetMetricConstants.Submittals, 12, Today.AddDays(1));              // tomorrow
        AddTarget(null, RecruiterTargetMetricConstants.Offers, 3, Today.AddDays(1));                   // nothing in force yet

        var desk = await Desk().GetMineAt(Now);

        Assert.Equal(10m, Metric(desk, DeskMetricConstants.Submittals).Target);
        Assert.Null(Metric(desk, DeskMetricConstants.Offers).Target);
    }

    [Fact]
    public async Task AZeroRow_TakesTheTargetAway_AndAnotherPersonsPersonalTargetIsNotMine()
    {
        var (_, me) = RecruiterOnJob();
        var someoneElse = SeedUser("Olga");
        AddTarget(null, RecruiterTargetMetricConstants.Submittals, 10, new DateOnly(2026, 1, 1));
        AddTarget(me, RecruiterTargetMetricConstants.Submittals, 0, new DateOnly(2026, 9, 1));          // exempt
        AddTarget(null, RecruiterTargetMetricConstants.Interviews, 5, new DateOnly(2026, 1, 1));
        AddTarget(someoneElse, RecruiterTargetMetricConstants.Interviews, 9, new DateOnly(2026, 1, 1));

        var desk = await Desk().GetMineAt(Now);

        Assert.Null(Metric(desk, DeskMetricConstants.Submittals).Target);
        Assert.Equal(5m, Metric(desk, DeskMetricConstants.Interviews).Target);
        Assert.False(Metric(desk, DeskMetricConstants.Interviews).TargetIsPersonal);
    }

    [Fact]
    public async Task ASpreadTarget_ReachesTheSpreadTile_OnlyForSomeoneWithViewRates()
    {
        var (_, me) = RecruiterOnJob(RatePermissions);
        AddTarget(null, RecruiterTargetMetricConstants.Spread, 3000, new DateOnly(2026, 1, 1));
        AddTarget(me, RecruiterTargetMetricConstants.Spread, 4500, new DateOnly(2026, 9, 1));

        var withRates = (await Desk().GetMineAt(Now)).Spread!;
        Assert.Equal(4500m, withRates.Target);
        Assert.True(withRates.TargetIsPersonal);

        // Without ViewRates there is no spread tile at all, and the count tiles never see a spread row.
        SignInAsUserWithPermissions(RecruiterPermissions);
        var without = await Desk().GetMineAt(Now);
        Assert.Null(without.Spread);
        Assert.All(without.Metrics, m => Assert.Null(m.Target));
    }

    // ---------- Chunk 64b: the starts-not-clear tile ----------

    /// <summary>A scheduled start on a new job that requires BLS (the clinician has none), at 720 a week; returns the assignment id.</summary>
    private Guid Starting(World world, string first, int startOffset, int endOffset, Guid? recruiter = null, bool requireBls = true)
    {
        var job = SeedJob(world, title: $"{first} job");
        SetRecruiter(job, recruiter);
        if (requireBls)
        {
            using var context = OpenTenantContext();
            var type = context.CredentialType.FirstOrDefault(x => x.Name == "BLS") ?? new TenantEntity.CredentialType { Name = "BLS", Category = CredentialCategoryConstants.Certification };
            if (context.Entry(type).State == EntityState.Detached)
                context.CredentialType.Add(type);
            context.JobCredentialRequirement.Add(new TenantEntity.JobCredentialRequirement { JobId = job, CredentialTypeId = type.Id, IsRequired = true });
            context.SaveChanges();
        }

        var assignment = Placed(world, first, startOffset, endOffset, jobId: job);
        Rate(assignment, 50m, 70m);
        return assignment;
    }

    [Fact]
    public async Task ClearToStart_CountsMyScheduledStartsWhoseRequiredCredentialsAreNotReady_AndTheGpWithViewRates()
    {
        var (world, me) = RecruiterOnJob(RatePermissions);
        Starting(world, "Ada", 5, 11, me);           // 7 days: 720
        Starting(world, "Bea", 14, 27, me);          // 14 days: 1440
        Starting(world, "Cleo", 15, 30, me);         // beyond 14 days
        Starting(world, "Dot", -3, 30, me);          // already started
        Starting(world, "Eve", 5, 30, me, requireBls: false);   // nothing required
        var someoneElse = SeedUser("Olga");
        Starting(world, "Fay", 5, 30, someoneElse);  // not mine

        var tile = (await Desk().GetMineAt(Now)).ClearToStart!;

        Assert.Equal(14, tile.Days);
        Assert.Equal(2, tile.MyCount);
        Assert.Equal(2160m, tile.MyGpAtRisk);
    }

    [Fact]
    public async Task ClearToStart_WithoutViewRates_HasTheCountButNoMoney()
    {
        var (world, me) = RecruiterOnJob();
        Starting(world, "Ada", 5, 11, me);

        var tile = (await Desk().GetMineAt(Now)).ClearToStart!;

        Assert.Equal(1, tile.MyCount);
        Assert.Null(tile.MyGpAtRisk);
    }

    [Fact]
    public async Task ClearToStart_WithNothingToShow_IsAZeroTile_AndWithoutViewCandidatesThereIsNoTile()
    {
        var (world, me) = RecruiterOnJob();
        Starting(world, "Ada", 5, 11, me, requireBls: false);

        var tile = (await Desk().GetMineAt(Now)).ClearToStart!;
        Assert.Equal(0, tile.MyCount);

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage);
        Assert.Null((await Desk().GetMineAt(Now)).ClearToStart);
    }
}
