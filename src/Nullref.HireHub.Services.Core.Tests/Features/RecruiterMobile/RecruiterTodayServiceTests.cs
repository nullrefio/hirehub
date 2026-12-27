using Nullref.HireHub.Services.Core.Features.RecruiterMobile.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.RecruiterMobile;

/// <summary>GET recruiter/today: every section, the caps and totals, the hiring-manager variant and the clock rules (MOBILE-APP-PLAN.md sections 5.2 and 5.3).</summary>
public class RecruiterTodayServiceTests : RecruiterMobileTestBase
{
    private static readonly PermissionConstants[] RecruiterPermissions =
        [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard, PermissionConstants.MoveTicketStage];

    private (World World, Guid UserId) RecruiterOnJob()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(RecruiterPermissions);
        SetRecruiter(world.JobId, me);
        return (world, me);
    }

    // ---------- new applicants ----------

    [Fact]
    public async Task NewApplicants_AreTheLastSevenDaysInAnAppliedStageOnMyJobs_NewestFirst()
    {
        var (world, _) = RecruiterOnJob();
        var other = SeedJob(world, title: "Someone else's job");
        var fresh = SeedTicketAt(world, Now.AddDays(-1));
        var fresher = SeedTicketAt(world, Now.AddHours(-2));
        var tooOld = SeedTicketAt(world, Now.AddDays(-8));                       // too old
        SeedTicketAt(world, Now.AddDays(-1), jobId: other);          // not my job
        SeedTicketAt(world, Now.AddDays(-1), stageId: world.OnHoldStageId); // not Active
        SetMilestone(world.NoTargetStageId, StageMilestoneConstants.Screen);
        SeedTicketAt(world, Now.AddDays(-1), stageId: world.NoTargetStageId); // past Applied

        var today = await BuildToday().GetAt(Now, null);

        Assert.False(today.IsHiringManagerMode);
        Assert.Equal(2, today.NewApplicantsTotal);
        Assert.Equal([fresher, fresh], today.NewApplicants.Select(x => x.TicketId));
        var card = today.NewApplicants[0];
        Assert.Equal("Ada Lovelace", card.CandidateName);
        Assert.Equal("Staff Nurse", card.JobTitle);
        Assert.Equal("Phone screen", card.StageName);
    }

    [Fact]
    public async Task NewApplicants_AlsoCoverJobsWhereIHoldAnyJobRole_ButNotClosedJobs()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(RecruiterPermissions);
        var coordinated = SeedJob(world, title: "Coordinated");
        var closed = SeedJob(world, title: "Closed");
        Grant(me, coordinated, JobRoleConstants.Coordinator);
        SetRecruiter(closed, me);
        SetJobOpen(closed, false);
        var visible = SeedTicketAt(world, Now.AddHours(-1), jobId: coordinated);
        SeedTicketAt(world, Now.AddHours(-1), jobId: closed);

        var today = await BuildToday().GetAt(Now, null);

        Assert.Equal([visible], today.NewApplicants.Select(x => x.TicketId));
    }

    [Fact]
    public async Task NewApplicants_OnAConfidentialJobAreHidden_UnlessTheCallerHoldsAGrantOnIt()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(RecruiterPermissions);
        var secret = SeedJob(world, confidential: true, title: "Secret");
        SetRecruiter(secret, me);
        SeedTicketAt(world, Now.AddHours(-1), jobId: secret);

        Assert.Empty((await BuildToday().GetAt(Now, null)).NewApplicants);

        Grant(me, secret, JobRoleConstants.Recruiter);

        Assert.Single((await BuildToday().GetAt(Now, null)).NewApplicants);
    }

    // ---------- stalled ----------

    [Fact]
    public async Task Stalled_ListsActiveTicketsPastTheirStageTarget_TheLongestOverdueFirst()
    {
        var (world, _) = RecruiterOnJob();                          // Phone screen: target 4 days; Review: no target
        var slightlyLate = SeedTicketAt(world, Now.AddDays(-20), enteredAt: Now.AddDays(-5));
        var veryLate = SeedTicketAt(world, Now.AddDays(-20), enteredAt: Now.AddDays(-12));
        SeedTicketAt(world, Now.AddDays(-20), enteredAt: Now.AddDays(-3));                                  // within target
        SeedTicketAt(world, Now.AddDays(-20), stageId: world.NoTargetStageId, enteredAt: Now.AddDays(-30)); // no target
        SeedTicketAt(world, Now.AddDays(-20), stageId: world.OnHoldStageId, enteredAt: Now.AddDays(-30));   // on hold is never stalled

        var today = await BuildToday().GetAt(Now, null);

        Assert.Equal(2, today.StalledTotal);
        Assert.Equal([veryLate, slightlyLate], today.Stalled.Select(x => x.TicketId));
        Assert.All(today.Stalled, x => Assert.True(x.IsStalled));
        Assert.Equal(12, today.Stalled[0].DaysInStage);
        Assert.Equal(4, today.Stalled[0].TargetDays);
    }

    [Fact]
    public async Task Stalled_ListsTenButCountsAll()
    {
        var (world, _) = RecruiterOnJob();
        for (var i = 0; i < 12; i++)
            SeedTicketAt(world, Now.AddDays(-20), enteredAt: Now.AddDays(-10 - i));

        var today = await BuildToday().GetAt(Now, null);

        Assert.Equal(12, today.StalledTotal);
        Assert.Equal(RecruiterTodayService.SectionCap, today.Stalled.Count);
        Assert.Equal(today.Stalled.Select(x => x.DaysInStage).OrderByDescending(x => x), today.Stalled.Select(x => x.DaysInStage));
    }

    [Fact]
    public async Task Stalled_ShowsTheBlockedReasonOfACard()
    {
        var (world, _) = RecruiterOnJob();
        SeedTicketAt(world, Now.AddDays(-20), enteredAt: Now.AddDays(-9), blockedReason: "Waiting on the licence check");

        var today = await BuildToday().GetAt(Now, null);

        Assert.Equal("Waiting on the licence check", Assert.Single(today.Stalled).BlockedReason);
    }

    // ---------- scorecards owed ----------

    [Fact]
    public async Task ScorecardsOwed_AreFinishedInterviewsOfMineWithAKitAndNoSubmittedScorecard()
    {
        var (world, me) = RecruiterOnJob();
        var other = SeedUser("Olga");
        var ticket = SeedTicketAt(world, Now.AddDays(-5));

        var owed = SeedPanel(ticket, Now.AddDays(-2), [me, other]);
        var submitted = SeedPanel(ticket, Now.AddDays(-3), [me]);
        SeedScorecard(submitted.KitId!.Value, me, ScorecardRatingConstants.Yes);
        var draft = SeedPanel(ticket, Now.AddDays(-4), [me]);
        SeedScorecard(draft.KitId!.Value, me, null, ScorecardSubmissionStatusConstants.Draft);
        SeedPanel(ticket, Now.AddDays(-2), [me], withKit: false);                                  // no kit: nothing to submit
        SeedPanel(ticket, Now.AddDays(-2), [me], status: InterviewPanelStatusConstants.Cancelled);  // cancelled
        SeedPanel(ticket, Now.AddDays(-2), [other]);                                               // not mine
        SeedPanel(ticket, Now.AddDays(2), [me]);                                                   // not finished
        SeedPanel(ticket, Now.AddDays(-90), [me]);                                                 // forgotten long ago

        var today = await BuildToday().GetAt(Now, null);

        Assert.Equal(2, today.ScorecardsOwedTotal);
        Assert.Equal([draft.PanelId, owed.PanelId], today.ScorecardsOwed.Select(x => x.InterviewPanelId));
        Assert.Equal("Ada Lovelace", today.ScorecardsOwed[0].CandidateName);
        Assert.Equal("Staff Nurse", today.ScorecardsOwed[0].JobTitle);
    }

    [Fact]
    public async Task ScorecardsOwed_AreDroppedOnceTheCandidateIsRejected()
    {
        var (world, me) = RecruiterOnJob();
        var ticket = SeedTicketAt(world, Now.AddDays(-5), stageId: world.RejectedStageId);
        SeedPanel(ticket, Now.AddDays(-2), [me]);

        Assert.Empty((await BuildToday().GetAt(Now, null)).ScorecardsOwed);
    }

    // ---------- offers ----------

    [Fact]
    public async Task OfferApprovals_AreOnlyForAnApprover_AndNeverOnATicketIScoredOnOrWhenAnotherApproverIsDesignated()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(PermissionConstants.ApproveOffer, PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard,
            PermissionConstants.ViewCompensation);
        var plain = SeedTicketAt(world, Now.AddDays(-5));
        var scoredOn = SeedTicketAt(world, Now.AddDays(-5), candidateId: SeedCandidate("Sam", "Scored"));
        var designatedJob = SeedJob(world, title: "Designated");
        var designated = SeedTicketAt(world, Now.AddDays(-5), jobId: designatedJob, candidateId: SeedCandidate("Dee", "Signed"));
        Grant(SeedUser("Boss"), designatedJob, JobRoleConstants.Approver);
        var pendingPlain = SeedPendingOffer(plain, Now.AddDays(-1), 120000m);
        SeedPendingOffer(scoredOn, Now.AddDays(-2));
        SeedPendingOffer(designated, Now.AddDays(-3));
        var panel = SeedPanel(scoredOn, Now.AddDays(-4), [me]);
        SeedScorecard(panel.KitId!.Value, me, ScorecardRatingConstants.Yes);

        var today = await BuildToday().GetAt(Now, null);

        Assert.Equal(1, today.OfferApprovalsTotal);
        var approval = Assert.Single(today.OfferApprovals);
        Assert.Equal(pendingPlain, approval.OfferId);
        Assert.Equal("Ada Lovelace", approval.CandidateName);
        Assert.Equal(120000m, approval.CompensationAmount);
    }

    [Fact]
    public async Task OfferApprovals_HideTheCompensation_WithoutViewCompensation_AndAreEmptyWithoutApproveOffer()
    {
        var world = SeedWorld();
        var ticket = SeedTicketAt(world, Now.AddDays(-5));
        SeedPendingOffer(ticket, Now.AddDays(-1));

        SignInAsUserWithPermissions(PermissionConstants.ApproveOffer, PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);
        var approver = Assert.Single((await BuildToday().GetAt(Now, null)).OfferApprovals);
        Assert.Null(approver.CompensationAmount);

        SignInAsUserWithPermissions(RecruiterPermissions);
        Assert.Empty((await BuildToday().GetAt(Now, null)).OfferApprovals);
    }

    // ---------- interviews today ----------

    [Fact]
    public async Task InterviewsToday_AreTheCallersLocalDay_InTimeOrder()
    {
        var (world, me) = RecruiterOnJob();
        var ticket = SeedTicketAt(world, Now.AddDays(-5));
        // Now is 2026-09-30 12:00 UTC = 07:00 in Chicago (CDT, UTC-5): that local day runs 05:00 UTC to 05:00 UTC the next day.
        var late = SeedPanel(ticket, new DateTime(2026, 10, 1, 3, 30, 0, DateTimeKind.Utc), [me]);       // 22:30 local: today
        var early = SeedPanel(ticket, new DateTime(2026, 9, 30, 13, 0, 0, DateTimeKind.Utc), [me]);      // 08:00 local: today
        SeedPanel(ticket, new DateTime(2026, 9, 30, 4, 0, 0, DateTimeKind.Utc), [me]);                   // 23:00 yesterday local
        SeedPanel(ticket, new DateTime(2026, 10, 1, 6, 0, 0, DateTimeKind.Utc), [me]);                   // 01:00 tomorrow local
        SeedPanel(ticket, new DateTime(2026, 9, 30, 15, 0, 0, DateTimeKind.Utc), [SeedUser("Olga")]);   // not mine
        SeedPanel(ticket, new DateTime(2026, 9, 30, 16, 0, 0, DateTimeKind.Utc), [me], status: InterviewPanelStatusConstants.Cancelled);

        var chicago = await BuildToday().GetAt(Now, "America/Chicago");
        var utc = await BuildToday().GetAt(Now, null);
        var unknownZone = await BuildToday().GetAt(Now, "Mars/Olympus");

        Assert.Equal([early.PanelId, late.PanelId], chicago.InterviewsToday.Select(x => x.InterviewPanelId));
        Assert.Equal(2, chicago.InterviewsTodayTotal);
        // UTC day: 00:00 to 24:00 on 30 September.
        Assert.Equal(2, utc.InterviewsTodayTotal);
        Assert.DoesNotContain(late.PanelId, utc.InterviewsToday.Select(x => x.InterviewPanelId));
        Assert.Equal(utc.InterviewsToday.Select(x => x.InterviewPanelId), unknownZone.InterviewsToday.Select(x => x.InterviewPanelId));
    }

    [Theory]
    [InlineData("America/Chicago", 2026, 9, 30, 12, 2026, 9, 30, 5, 2026, 10, 1, 5)]
    [InlineData("Europe/Berlin", 2026, 9, 30, 23, 2026, 9, 30, 22, 2026, 10, 1, 22)]
    [InlineData(null, 2026, 9, 30, 12, 2026, 9, 30, 0, 2026, 10, 1, 0)]
    [InlineData("Not/AZone", 2026, 9, 30, 12, 2026, 9, 30, 0, 2026, 10, 1, 0)]
    public void LocalDayBounds_AreTheZonesCalendarDayInUtc(string? zone, int ny, int nm, int nd, int nh, int sy, int sm, int sd, int sh, int ey, int em, int ed, int eh)
    {
        var (start, end) = RecruiterTodayService.LocalDayBounds(new DateTime(ny, nm, nd, nh, 0, 0, DateTimeKind.Utc), zone);

        Assert.Equal(new DateTime(sy, sm, sd, sh, 0, 0, DateTimeKind.Utc), start);
        Assert.Equal(new DateTime(ey, em, ed, eh, 0, 0, DateTimeKind.Utc), end);
    }

    // ---------- unread messages ----------

    [Fact]
    public async Task UnreadMessages_AreCandidateConversationsIAmInWithMessagesFromOthersAfterMyLastRead()
    {
        var (world, me) = RecruiterOnJob();
        var ticket = SeedTicketAt(world, Now.AddDays(-5));
        var colleague = SeedUser("Cole");
        var unread = SeedConversation(ticket, "ada@example.com", me, colleague);
        SeedMessage(unread, "ada@example.com", null, "first", Now.AddHours(-5));
        SeedMessage(unread, "ada@example.com", null, "second", Now.AddHours(-4));
        SeedMessage(unread, null, colleague, "colleague reply", Now.AddHours(-3));
        SeedMessage(unread, null, me, "my own message", Now.AddHours(-2));    // never unread to myself

        var read = SeedConversation(ticket, "ada@example.com", me);
        SeedMessage(read, "ada@example.com", null, "old", Now.AddHours(-9));
        MarkRead(read, me, Now.AddHours(-8));

        var notMine = SeedConversation(ticket, "ada@example.com", colleague);
        SeedMessage(notMine, "ada@example.com", null, "for the colleague", Now.AddHours(-1));

        var today = await BuildToday().GetAt(Now, null);

        var conversation = Assert.Single(today.UnreadMessages);
        Assert.Equal(unread, conversation.ConversationId);
        Assert.Equal(3, conversation.UnreadCount);
        Assert.Equal(3, today.UnreadMessagesTotal);
        Assert.Equal(1, today.UnreadMessagesConversations);
    }

    [Fact]
    public async Task UnreadMessages_AfterReadingTheConversation_AreGone()
    {
        var (world, me) = RecruiterOnJob();
        var conversation = SeedConversation(SeedTicketAt(world, Now.AddDays(-5)), "ada@example.com", me);
        SeedMessage(conversation, "ada@example.com", null, "hi", Now.AddHours(-3));
        MarkRead(conversation, me, Now.AddHours(-1));

        Assert.Empty((await BuildToday().GetAt(Now, null)).UnreadMessages);
    }

    // ---------- hiring-manager mode ----------

    [Fact]
    public async Task HiringManagerMode_ShowsOnlyCandidatesToReview_ScorecardsOwedAndApprovals()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions();                      // no tenant-wide permission at all
        Grant(me, world.JobId, JobRoleConstants.HiringManager);
        SetMilestone(world.ActiveStageId, StageMilestoneConstants.ApplicationReview);
        var review = SeedTicketAt(world, Now.AddDays(-9), enteredAt: Now.AddDays(-9));  // also stalled: must not be listed as stalled in this mode
        SeedTicketAt(world, Now.AddHours(-1), stageId: world.OnHoldStageId);
        SetMilestone(world.NoTargetStageId, StageMilestoneConstants.Interview);
        SeedTicketAt(world, Now.AddDays(-2), stageId: world.NoTargetStageId);                    // past review
        var done = SeedTicketAt(world, Now.AddDays(-5), candidateId: SeedCandidate("Ivy", "Interviewer"));
        var owed = SeedPanel(done, Now.AddDays(-1), [me]);
        SeedPanel(done, new DateTime(2026, 9, 30, 15, 0, 0, DateTimeKind.Utc), [me]);               // an interview today: not part of this mode
        var conversation = SeedConversation(done, "ivy@example.com", me);
        SeedMessage(conversation, "ivy@example.com", null, "hi", Now.AddHours(-2));

        var today = await BuildToday().GetAt(Now, null);

        Assert.True(today.IsHiringManagerMode);
        Assert.Equal(new[] { done, review }.Order(), today.ToReview.Select(x => x.TicketId).Order());
        Assert.Equal(2, today.ToReviewTotal);
        Assert.Equal([owed.PanelId], today.ScorecardsOwed.Select(x => x.InterviewPanelId));
        Assert.Empty(today.NewApplicants);
        Assert.Empty(today.Stalled);
        Assert.Empty(today.InterviewsToday);
        Assert.Empty(today.UnreadMessages);
        Assert.Equal(today.ToReviewTotal + today.ScorecardsOwedTotal, today.ActionCount);
    }

    [Fact]
    public async Task HiringManagerMode_ToReview_IsOnlyForJobsWhereTheCallerIsTheHiringManager()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions();
        var other = SeedJob(world, title: "Interviewing only");
        Grant(me, other, JobRoleConstants.Interviewer);
        SeedTicketAt(world, Now.AddDays(-1), jobId: other);
        SeedTicketAt(world, Now.AddDays(-1));

        var today = await BuildToday().GetAt(Now, null);

        Assert.True(today.IsHiringManagerMode);
        Assert.Empty(today.ToReview);
    }

    [Fact]
    public async Task AUserWithViewKanbanBoardOrMoveTicketStage_IsNotInHiringManagerMode()
    {
        SeedWorld();
        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        Assert.False((await BuildToday().GetAt(Now, null)).IsHiringManagerMode);

        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        Assert.False((await BuildToday().GetAt(Now, null)).IsHiringManagerMode);
    }

    [Fact]
    public async Task ActionCount_AddsUpTheTotals()
    {
        var (world, me) = RecruiterOnJob();
        SeedTicketAt(world, Now.AddHours(-3));                                  // new applicant
        SeedTicketAt(world, Now.AddDays(-20), enteredAt: Now.AddDays(-8));      // stalled
        var ticket = SeedTicketAt(world, Now.AddDays(-20), enteredAt: Now.AddDays(-1));
        SeedPanel(ticket, Now.AddDays(-1), [me]);                                // scorecard owed
        var conversation = SeedConversation(ticket, "ada@example.com", me);
        SeedMessage(conversation, "ada@example.com", null, "hi", Now.AddHours(-2));

        var today = await BuildToday().GetAt(Now, null);

        Assert.Equal(1 + 1 + 1 + 1, today.ActionCount);
    }

    // ---------- isolation ----------

    [Fact]
    public async Task Today_NeverSeesAnotherTenantsData()
    {
        var (world, _) = RecruiterOnJob();
        SeedTicketAt(world, Now.AddHours(-1));

        // Another tenant has its own database: the same user id owning a job there with a fresh applicant must not show up here.
        var otherTenantId = Guid.NewGuid();
        var otherOptions = new DbContextOptionsBuilder<TenantDataContextType>().UseInMemoryDatabase($"other-{otherTenantId:N}").Options;
        using (var other = TenantDataContextType.Create(otherOptions, otherTenantId))
        {
            other.Database.EnsureCreated();
            var pipeline = new TenantEntity.Pipeline { Name = "p" };
            other.Pipeline.Add(pipeline);
            var stage = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Applied", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied };
            other.PipelineStage.Add(stage);
            var job = new TenantEntity.Job { Title = "Elsewhere", PipelineId = pipeline.Id, RecruiterUserId = userContext.UserId };
            var candidate = new TenantEntity.Candidate { FirstName = "Eve", LastName = "Else" };
            other.Job.Add(job);
            other.Candidate.Add(candidate);
            other.Ticket.Add(new TenantEntity.Ticket { PortalToken = "x", Title = "t", CandidateId = candidate.Id, JobId = job.Id, CurrentStageId = stage.Id });
            other.SaveChanges();
        }

        var today = await BuildToday().GetAt(DateTime.UtcNow, null);

        Assert.DoesNotContain(today.NewApplicants, x => x.JobTitle == "Elsewhere");
        Assert.Single((await BuildToday().GetAt(Now, null)).NewApplicants);
    }
}
