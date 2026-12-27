using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Features.Queue.Models;
using Nullref.HireHub.Services.Core.Features.Queue.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Filtering;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Queue;

/// <summary>
/// Chunk 60b: the seven fixed queues and the pinned saved views. Each rule has its edges (the same strictness as the chunk it reuses), a count always equals the length of its list, a page is a slice of the same
/// due-time order, and visibility is the board's. The clock is the board-signals one (Wednesday 2026-09-30 12:00 UTC).
/// </summary>
public class QueueServiceTests : CredentialReadinessTestBase
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now);

    private sealed class FixedClockQueueService(
        IServiceConfiguration serviceConfiguration,
        IJobAuthorizationService jobAuthorizationService,
        ITicketFilterEvaluator filterEvaluator,
        ITicketGridService ticketGridService,
        ICredentialExpiryRadarService radar)
        : QueueService(serviceConfiguration, jobAuthorizationService, filterEvaluator, ticketGridService, radar)
    {
        protected override DateTime NowUtc() => Now;
    }

    private QueueService Queues()
    {
        var jobs = GetJobAuthorizationService();
        var filter = new TicketFilterEvaluator();
        var grid = GetService<TicketGridService>(jobs, filter, GetService<BoardSignalsService>(jobs, filter));
        return GetService<FixedClockQueueService>(jobs, filter, grid, GetService<CredentialExpiryRadarService>(jobs));
    }

    /// <summary>A ticket created at <paramref name="createdAt"/> (CreatedTimestamp is stamped at insert time, so it is forced), entered into its stage at the same moment.</summary>
    private Guid SeedTicketAt(World world, DateTime createdAt, Guid? stageId = null, Guid? jobId = null, Guid? candidateId = null)
    {
        using var context = OpenTenantContext();
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"), Title = "card", CandidateId = candidateId ?? world.CandidateId, JobId = jobId ?? world.JobId,
            CurrentStageId = stageId ?? world.ActiveStageId, CurrentStageEnteredAt = createdAt,
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        ticket.GetType().GetProperty("CreatedTimestamp")!.SetValue(ticket, createdAt);
        context.SaveChanges();
        return ticket.Id;
    }

    private void SetRecruiter(Guid jobId, Guid? userId)
    {
        using var context = OpenTenantContext();
        context.Job.Single(x => x.Id == jobId).RecruiterUserId = userId;
        context.SaveChanges();
    }

    private Guid SeedConversation(Guid ticketId, string candidateEmail, params Guid[] staffUserIds)
    {
        using var context = OpenTenantContext();
        var candidateParty = context.Party.FirstOrDefault(x => x.CandidateEmail == candidateEmail) ?? new TenantEntity.Party { CandidateEmail = candidateEmail };
        if (context.Entry(candidateParty).State == EntityState.Detached)
            context.Party.Add(candidateParty);
        var conversation = new TenantEntity.Conversation { TicketId = ticketId, Subject = "Hello", LastMessageTimestamp = Now };
        context.Conversation.Add(conversation);
        context.ConversationParticipant.Add(new TenantEntity.ConversationParticipant { ConversationId = conversation.Id, PartyId = candidateParty.Id });
        foreach (var staffId in staffUserIds)
        {
            var party = context.Party.FirstOrDefault(x => x.StaffUserId == staffId) ?? new TenantEntity.Party { StaffUserId = staffId };
            if (context.Entry(party).State == EntityState.Detached)
                context.Party.Add(party);
            context.ConversationParticipant.Add(new TenantEntity.ConversationParticipant { ConversationId = conversation.Id, PartyId = party.Id });
        }

        context.SaveChanges();
        return conversation.Id;
    }

    private void SeedMessage(Guid conversationId, string? candidateEmail, Guid? staffUserId, string body, DateTime at)
    {
        using var context = OpenTenantContext();
        var senderId = candidateEmail != null
            ? context.Party.Single(x => x.CandidateEmail == candidateEmail).Id
            : context.Party.Single(x => x.StaffUserId == staffUserId).Id;
        context.Message.Add(new TenantEntity.Message { ConversationId = conversationId, SenderPartyId = senderId, Body = body, SentTimestamp = at });
        context.SaveChanges();
    }

    private async Task<PaginatedResponseModel<QueueItemModel>> Page(QueueKindConstants kind, QueueListQueryModel? query = null) => await Queues().List(kind, query ?? new QueueListQueryModel { PageSize = 200 });

    private async Task<List<Guid>> Ids(QueueKindConstants kind, QueueListQueryModel? query = null) => (await Page(kind, query)).Items.Select(x => x.Row.TicketId).ToList();

    private async Task<int> CountOf(QueueKindConstants kind, bool mine = false, Guid? clientId = null)
        => (await Queues().GetCounts(mine, clientId)).Items.Single(x => x.Kind == kind).Count;

    /// <summary>The count and the list must agree, for every queue the viewer can work, with every scope.</summary>
    private async Task AssertCountsEqualLists(bool mine = false, Guid? clientId = null)
    {
        var counts = await Queues().GetCounts(mine, clientId);
        foreach (var item in counts.Items)
        {
            var page = await Page(item.Kind, new QueueListQueryModel { Mine = mine, ClientId = clientId, PageSize = 200 });
            Assert.Equal(item.Count, page.Items.Count);
            Assert.Equal(item.Count, page.TotalItems);
        }
    }

    private Guid AddStage(World world, string name, StageMilestoneConstants milestone, StageKindConstants kind = StageKindConstants.Active, int? target = null)
    {
        using var context = OpenTenantContext();
        var stage = new TenantEntity.PipelineStage { PipelineId = world.PipelineId, Name = name, Ordinal = 50 + context.PipelineStage.Count(), Kind = kind, Milestone = milestone, TargetDays = target };
        context.PipelineStage.Add(stage);
        context.SaveChanges();
        return stage.Id;
    }

    private void Transition(Guid ticketId, Guid? from, Guid to, Guid? actor, bool automated = false)
    {
        using var context = OpenTenantContext();
        context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
        {
            TicketId = ticketId, FromStageId = from, ToStageId = to, OccurredAt = Now.AddHours(-30), ActorUserId = actor, IsAutomated = automated,
        });
        context.SaveChanges();
    }

    private void Email(Guid ticketId, Guid sentBy)
    {
        using var context = OpenTenantContext();
        context.TicketEmail.Add(new TenantEntity.TicketEmail { TicketId = ticketId, ToEmail = "ada@example.com", Subject = "Hello", Body = "Hi", SentAt = Now.AddHours(-30), SentByUserId = sentBy });
        context.SaveChanges();
    }

    private Guid Submit(Guid ticketId, SubmittalStatusConstants status, double hoursAgo)
    {
        using var context = OpenTenantContext();
        var submittal = new TenantEntity.Submittal { TicketId = ticketId, SubmittedAt = Now.AddHours(-hoursAgo), SubmittedByUserId = Guid.NewGuid(), Status = status };
        context.Submittal.Add(submittal);
        context.SaveChanges();
        return submittal.Id;
    }

    private void SetCompany(Action<TenantEntity.Company> change)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
        {
            company = new TenantEntity.Company { Name = "Acme" };
            context.Company.Add(company);
        }

        change(company);
        context.SaveChanges();
    }

    // ---------- Not contacted ----------

    [Fact]
    public async Task NotContacted_NeedsMoreThan24Hours_AndNoEmail_NoStaffMessage_NoPersonsMove_OldestFirst()
    {
        var world = SeedWorld();
        var me = SignInAsAdmin();
        var candidateOnly = SeedTicketAt(world, Now.AddHours(-40));
        var conversation = SeedConversation(candidateOnly, "ada@example.com", me);
        SeedMessage(conversation, "ada@example.com", null, "Is the job still open?", Now.AddHours(-39));
        var automatedMove = SeedTicketAt(world, Now.AddHours(-100));
        Transition(automatedMove, world.NoTargetStageId, world.ActiveStageId, null, automated: true);
        var firstPlacement = SeedTicketAt(world, Now.AddHours(-60));
        Transition(firstPlacement, null, world.ActiveStageId, me);
        var justOver = SeedTicketAt(world, Now.AddHours(-25));

        SeedTicketAt(world, Now.AddHours(-24));                                       // exactly 24 hours: not yet
        SeedTicketAt(world, Now.AddHours(-23));
        Email(SeedTicketAt(world, Now.AddHours(-50)), me);
        var messaged = SeedTicketAt(world, Now.AddHours(-50));
        SeedMessage(SeedConversation(messaged, "ada@example.com", me), null, me, "Hello Ada", Now.AddHours(-49));
        var moved = SeedTicketAt(world, Now.AddHours(-50));
        Transition(moved, world.NoTargetStageId, world.ActiveStageId, me);
        SeedTicketAt(world, Now.AddHours(-50), stageId: world.OnHoldStageId);          // paused, not waiting for a first contact
        SeedTicketAt(world, Now.AddHours(-50), stageId: world.RejectedStageId);

        var page = await Page(QueueKindConstants.NotContacted);

        Assert.Equal([automatedMove, firstPlacement, candidateOnly, justOver], page.Items.Select(x => x.Row.TicketId));
        Assert.Equal(Now.AddHours(-1), page.Items[^1].DueAt);
        Assert.Equal(BoardDueStateConstants.Late, page.Items[^1].DueState);
        Assert.Contains("1d since it arrived", page.Items[^1].Detail);
        Assert.Equal(4, await CountOf(QueueKindConstants.NotContacted));
        await AssertCountsEqualLists();
    }

    // ---------- Awaiting client ----------

    [Fact]
    public async Task AwaitingClient_IsThe58bNoReplyRule_OncePerTicket_WithTheWorstWait()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        var three = SeedTicket(world);
        Submit(three, SubmittalStatusConstants.Sent, 74);
        var five = SeedTicket(world);
        Submit(five, SubmittalStatusConstants.Sent, 30);
        Submit(five, SubmittalStatusConstants.ClientReviewing, 125);
        Submit(SeedTicket(world), SubmittalStatusConstants.Sent, 47);
        Submit(SeedTicket(world), SubmittalStatusConstants.Sent, 48);                  // exactly the window: not yet
        Submit(SeedTicket(world), SubmittalStatusConstants.InterviewRequested, 300);
        Submit(SeedTicket(world), SubmittalStatusConstants.Withdrawn, 300);

        var page = await Page(QueueKindConstants.AwaitingClient);

        Assert.Equal([five, three], page.Items.Select(x => x.Row.TicketId));
        Assert.Equal(Now.AddHours(-125).AddHours(48), page.Items[0].DueAt);
        Assert.Equal("Sent 5d ago, no reply", page.Items[0].Detail);
        Assert.Equal(2, await CountOf(QueueKindConstants.AwaitingClient));
        await AssertCountsEqualLists();
    }

    [Fact]
    public async Task AwaitingClient_UsesTheCompanysFeedbackWindow()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        SetCompany(x => x.SubmittalFeedbackHours = 24);
        Submit(SeedTicket(world), SubmittalStatusConstants.Sent, 30);

        Assert.Equal(1, await CountOf(QueueKindConstants.AwaitingClient));
    }

    // ---------- Past target ----------

    [Fact]
    public async Task PastTarget_IsThe60aLateState_ActiveStagesWithATargetOnly_MostOverdueFirst()
    {
        var world = SeedWorld();                                                      // Phone screen: target 4 days
        SignInAsAdmin();
        var late5 = SeedTicket(world, daysInStage: 5);
        var late9 = SeedTicket(world, daysInStage: 9);
        SeedTicket(world, daysInStage: 4);                                            // exactly at the target: not late yet
        SeedTicket(world, daysInStage: 3);
        SeedTicket(world, world.NoTargetStageId, daysInStage: 99);
        SeedTicket(world, world.OnHoldStageId, daysInStage: 99);
        SeedTicket(world, world.HiredStageId, daysInStage: 99);

        var page = await Page(QueueKindConstants.PastTarget);

        Assert.Equal([late9, late5], page.Items.Select(x => x.Row.TicketId));
        Assert.Equal(Now.AddDays(-9).AddDays(4), page.Items[0].DueAt);
        Assert.Equal("Phone screen: 5d past its 4-day target", page.Items[0].Detail);
        Assert.All(page.Items, x => Assert.Equal(BoardDueStateConstants.Late, x.DueState));
        Assert.Equal(2, await CountOf(QueueKindConstants.PastTarget));
        await AssertCountsEqualLists();
    }

    // ---------- Interviews not scheduled ----------

    [Fact]
    public async Task InterviewsNotScheduled_NeedsAnInterviewOrOnsiteStage_WithNoFuturePanelAndNoOpenOffer()
    {
        var world = SeedWorld();
        var me = SignInAsAdmin();
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview, target: 3);
        var onsite = AddStage(world, "Onsite", StageMilestoneConstants.Onsite);
        var screen = AddStage(world, "Screen", StageMilestoneConstants.Screen);

        var nothing = SeedTicket(world, interview, daysInStage: 5);                   // target 3 days: due 2 days ago
        var onsiteNothing = SeedTicket(world, onsite, daysInStage: 8);                // no target: no due time, after the ones that have one
        var pastPanel = SeedTicket(world, interview, daysInStage: 1);
        SeedPanel(pastPanel, Now.AddDays(-2), [me]);
        var cancelled = SeedTicket(world, interview, daysInStage: 2);
        SeedPanel(cancelled, Now.AddDays(2), [me], status: InterviewPanelStatusConstants.Cancelled);
        var expiredOffer = SeedTicket(world, interview, daysInStage: 2);
        SeedSlotOffer(expiredOffer, Now.AddHours(-1));
        var fulfilledOffer = SeedTicket(world, interview, daysInStage: 2);
        SeedSlotOffer(fulfilledOffer, Now.AddDays(3), InterviewSlotOfferStatusConstants.Fulfilled);

        var futurePanel = SeedTicket(world, interview, daysInStage: 2);
        SeedPanel(futurePanel, Now.AddHours(2), [me]);
        var openOffer = SeedTicket(world, interview, daysInStage: 2);
        SeedSlotOffer(openOffer, Now.AddDays(3));
        SeedTicket(world, screen, daysInStage: 2);
        SeedTicket(world, world.ActiveStageId, daysInStage: 2);

        var page = await Page(QueueKindConstants.InterviewsNotScheduled);

        Assert.Equal(6, page.Items.Count);
        Assert.Equal(new[] { pastPanel, cancelled, expiredOffer, fulfilledOffer }.OrderBy(x => x), page.Items.Skip(1).Take(4).Select(x => x.Row.TicketId).Where(x => x != onsiteNothing).OrderBy(x => x));
        Assert.Equal(nothing, page.Items[0].Row.TicketId);                           // the only one with a target that has run out
        Assert.Equal(onsiteNothing, page.Items[^1].Row.TicketId);
        Assert.Null(page.Items[^1].DueAt);
        Assert.Null(page.Items[^1].DueState);
        Assert.DoesNotContain(page.Items, x => x.Row.TicketId == futurePanel || x.Row.TicketId == openOffer);
        Assert.Equal(6, await CountOf(QueueKindConstants.InterviewsNotScheduled));
        await AssertCountsEqualLists();
    }

    // ---------- Feedback owed ----------

    [Fact]
    public async Task FeedbackOwed_IsAFinishedPanelWithAnInterviewerWhoHasNotSubmitted_AfterTheReminderDelay()
    {
        var world = SeedWorld();
        var me = SignInAsAdmin();
        var other = SeedUser("Olga");
        var owedOne = SeedTicket(world);
        var panelOne = SeedPanel(owedOne, Now.AddHours(-30), [me, other]);              // ended 29 hours ago; delay 24
        SeedScorecard(panelOne.KitId!.Value, me, ScorecardRatingConstants.Yes);
        var owedTwo = SeedTicket(world);
        SeedPanel(owedTwo, Now.AddDays(-4), [me, other]);

        var done = SeedTicket(world);
        var donePanel = SeedPanel(done, Now.AddDays(-3), [me]);
        SeedScorecard(donePanel.KitId!.Value, me, ScorecardRatingConstants.Yes);
        var draftOnly = SeedTicket(world);
        var draftPanel = SeedPanel(draftOnly, Now.AddDays(-3), [me]);
        SeedScorecard(draftPanel.KitId!.Value, me, null, ScorecardSubmissionStatusConstants.Draft);
        SeedPanel(SeedTicket(world), Now.AddHours(-24), [me]);                          // ended 23 hours ago: inside the delay
        SeedPanel(SeedTicket(world), Now.AddDays(-3), [me], withKit: false);
        SeedPanel(SeedTicket(world), Now.AddDays(-3), [me], status: InterviewPanelStatusConstants.Cancelled);
        SeedPanel(SeedTicket(world, world.HiredStageId), Now.AddDays(-3), [me]);

        var page = await Page(QueueKindConstants.FeedbackOwed);

        Assert.Equal([owedTwo, draftOnly, owedOne], page.Items.Select(x => x.Row.TicketId));
        Assert.Equal(Now.AddDays(-4).AddHours(1).AddHours(24), page.Items[0].DueAt);
        Assert.Contains("2 interviewers have not submitted feedback", page.Items[0].Detail);
        Assert.Contains("1 interviewer has not submitted feedback", page.Items[2].Detail);
        Assert.Equal(3, await CountOf(QueueKindConstants.FeedbackOwed));
        await AssertCountsEqualLists();
    }

    [Fact]
    public async Task FeedbackOwed_UsesTheCompanysReminderDelay()
    {
        var world = SeedWorld();
        var me = SignInAsAdmin();
        SeedPanel(SeedTicket(world), Now.AddHours(-30), [me]);                          // ended 29 hours ago
        Assert.Equal(1, await CountOf(QueueKindConstants.FeedbackOwed));

        SetCompany(x => x.FeedbackReminderAfterHours = 48);

        Assert.Equal(0, await CountOf(QueueKindConstants.FeedbackOwed));
    }

    // ---------- Credentials expiring ----------

    [Fact]
    public async Task CredentialsExpiring_ListsTheRadarsItemsWithin30DaysOrExpired_OneRowPerTicket()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        var type = SeedType("RN licence");
        var typeTwo = SeedType("BLS");
        var soon = SeedReadyTicket(world, "soon@example.com", "Soon job");
        Give("soon@example.com", type, expiresOn: Today.AddDays(12));
        Give("soon@example.com", typeTwo, expiresOn: Today.AddDays(20));
        var expired = SeedReadyTicket(world, "gone@example.com", "Expired job");
        Give("gone@example.com", type, expiresOn: Today.AddDays(-3));
        var edge = SeedReadyTicket(world, "edge@example.com", "Edge job");
        Give("edge@example.com", type, expiresOn: Today.AddDays(30));
        var far = SeedReadyTicket(world, "far@example.com", "Far job");
        Give("far@example.com", type, expiresOn: Today.AddDays(31));
        var rejected = SeedReadyTicket(world, "bad@example.com", "Rejected job");
        Give("bad@example.com", type, CandidateCredentialStatusConstants.Rejected, Today.AddDays(5));

        var page = await Page(QueueKindConstants.CredentialsExpiring);

        Assert.Equal([expired.TicketId, soon.TicketId, edge.TicketId], page.Items.Select(x => x.Row.TicketId));
        Assert.Equal("RN licence expired 3d ago", page.Items[0].Detail);
        Assert.Equal("RN licence expires in 12d (and 1 more)", page.Items[1].Detail);
        Assert.Equal(new DateTime(2026, 9, 27, 0, 0, 0, DateTimeKind.Utc), page.Items[0].DueAt);
        Assert.Equal(3, await CountOf(QueueKindConstants.CredentialsExpiring));
        Assert.DoesNotContain(page.Items, x => x.Row.TicketId == far.TicketId || x.Row.TicketId == rejected.TicketId);
        await AssertCountsEqualLists();
    }

    // ---------- Not clear to start (Chunk 64b) ----------

    [Fact]
    public async Task ClearToStart_ListsScheduledStartsWithRequiredCredentialsNotReady_SoonestFirst_WithTheMissingItem()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        var bls = SeedType("BLS");
        var acls = SeedType("ACLS");
        Guid Starting(string first, int startOffset, int endOffset, bool require = true, AssignmentStatusConstants? stored = null)
        {
            var job = SeedJob(world, title: first);
            if (require)
            {
                Require(job, bls);
                Require(job, acls);
            }

            var ticket = SeedTicketAt(world, Now.AddDays(-20), stageId: world.HiredStageId, jobId: job, candidateId: SeedCandidate(first, "Nurse"));
            SeedAssignment(ticket, Today.AddDays(startOffset), Today.AddDays(endOffset), stored);
            return ticket;
        }

        var later = Starting("Later", 14, 100);
        var soon = Starting("Soon", 5, 90);
        Starting("Beyond", 15, 100);
        Starting("TodayStart", 0, 90);
        Starting("NoRequirements", 5, 90, require: false);
        Starting("Cancelled", 5, 90, stored: AssignmentStatusConstants.Cancelled);

        var page = await Page(QueueKindConstants.ClearToStart);

        Assert.Equal([soon, later], page.Items.Select(x => x.Row.TicketId));
        Assert.Equal(["Starts in 5 days; missing ACLS (+1 more)", "Starts in 14 days; missing ACLS (+1 more)"], page.Items.Select(x => x.Detail));
        Assert.Equal(2, await CountOf(QueueKindConstants.ClearToStart));
        await AssertCountsEqualLists();
    }

    [Fact]
    public async Task ClearToStart_AnUnverifiedCredentialIsListed_AndAReadyOneIsNot()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        var bls = SeedType("BLS");
        Guid Starting(string email, CandidateCredentialStatusConstants status)
        {
            var job = SeedJob(world, title: email);
            Require(job, bls);
            var candidate = SeedCandidate(email[..3], "Nurse");
            SetEmail(candidate, email);
            Give(email, bls, status, Today.AddDays(400));
            var ticket = SeedTicketAt(world, Now.AddDays(-20), stageId: world.HiredStageId, jobId: job, candidateId: candidate);
            SeedAssignment(ticket, Today.AddDays(6), Today.AddDays(90));
            return ticket;
        }

        var unverified = Starting("unv@candidate.test", CandidateCredentialStatusConstants.Submitted);
        Starting("ready@candidate.test", CandidateCredentialStatusConstants.Verified);

        var page = await Page(QueueKindConstants.ClearToStart);

        Assert.Equal([unverified], page.Items.Select(x => x.Row.TicketId));
        Assert.Equal("Starts in 6 days; BLS not yet verified", Assert.Single(page.Items).Detail);
    }

    [Fact]
    public async Task ClearToStart_KioskCountsNeverIncludeIt_AndMineNarrowsIt()
    {
        var world = SeedWorld();
        var me = SignInAsAdmin();
        var bls = SeedType("BLS");
        var job = SeedJob(world, title: "Starting");
        Require(job, bls);
        var ticket = SeedTicketAt(world, Now.AddDays(-20), stageId: world.HiredStageId, jobId: job, candidateId: SeedCandidate("Una", "Nurse"));
        SeedAssignment(ticket, Today.AddDays(3), Today.AddDays(90));

        Assert.Equal(1, await CountOf(QueueKindConstants.ClearToStart));
        Assert.Equal(0, await CountOf(QueueKindConstants.ClearToStart, mine: true));
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == ticket).AssignedToUserId = me;
            context.SaveChanges();
        }

        Assert.Equal(1, await CountOf(QueueKindConstants.ClearToStart, mine: true));
        Assert.DoesNotContain(await Queues().GetKioskCounts(), x => x.Kind == QueueKindConstants.ClearToStart);
        await AssertCountsEqualLists();
        await AssertCountsEqualLists(mine: true);
    }

    // ---------- Ending soon ----------

    [Fact]
    public async Task EndingSoon_IsTheDeskRule_TodayThrough28Days_ActiveOnly_WithNoOutcomeLogged_SoonestFirst()
    {
        var world = SeedWorld();
        var me = SignInAsAdmin();
        Guid Placed(string first, int startOffset, int endOffset, AssignmentStatusConstants? stored = null)
        {
            var ticket = SeedTicketAt(world, Now.AddDays(-90), stageId: world.HiredStageId, candidateId: SeedCandidate(first, "Nurse"));
            SeedAssignment(ticket, Today.AddDays(startOffset), Today.AddDays(endOffset), stored);
            return ticket;
        }

        var far = Placed("Far", -70, 28);
        var today = Placed("Today", -70, 0);
        var mid = Placed("Mid", -70, 9);
        Placed("TooFar", -70, 29);
        Placed("Gone", -90, -1);
        Placed("Early", -70, 10, AssignmentStatusConstants.EndedEarly);
        Placed("Cancelled", -70, 10, AssignmentStatusConstants.Cancelled);
        Placed("Scheduled", 3, 95);
        var handled = Placed("Handled", -70, 3);
        using (var context = OpenTenantContext())
        {
            var assignment = context.Assignment.Single(x => x.TicketId == handled);
            context.AssignmentRedeployOutcome.Add(new TenantEntity.AssignmentRedeployOutcome { AssignmentId = assignment.Id, Outcome = RedeployOutcomeConstants.NotInterested, RecordedByUserId = me });
            context.SaveChanges();
        }

        var page = await Page(QueueKindConstants.EndingSoon);

        Assert.Equal([today, mid, far], page.Items.Select(x => x.Row.TicketId));
        Assert.Equal(["Assignment ends today", "Assignment ends in 9d", "Assignment ends in 28d"], page.Items.Select(x => x.Detail));
        Assert.Equal(3, await CountOf(QueueKindConstants.EndingSoon));
        await AssertCountsEqualLists();
    }

    // ---------- order, paging, counts, scope ----------

    [Fact]
    public async Task APage_IsASliceOfTheSameDueTimeOrder_AndTheTotalIsTheWholeQueue()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        var ids = Enumerable.Range(5, 7).Select(days => SeedTicket(world, daysInStage: days)).ToList();   // 5 to 11 days: all past the 4-day target

        var all = await Ids(QueueKindConstants.PastTarget);
        var second = await Page(QueueKindConstants.PastTarget, new QueueListQueryModel { PageNumber = 2, PageSize = 3 });

        Assert.Equal(ids.AsEnumerable().Reverse(), all);
        Assert.Equal(all.Skip(3).Take(3), second.Items.Select(x => x.Row.TicketId));
        Assert.Equal(7, second.TotalItems);
        Assert.Equal(2, second.PageNumber);
        Assert.Equal(3, second.PageSize);
        Assert.Empty((await Page(QueueKindConstants.PastTarget, new QueueListQueryModel { PageNumber = 9, PageSize = 3 })).Items);
        Assert.Equal(QueueRulesLimit, (await Page(QueueKindConstants.PastTarget, new QueueListQueryModel { PageSize = 100_000 })).PageSize);
    }

    private const int QueueRulesLimit = 200;

    [Fact]
    public async Task EveryRowIsAGridRow_WithTheCandidateJobAndStage()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        var ticket = SeedTicket(world, daysInStage: 6);

        var item = Assert.Single((await Page(QueueKindConstants.PastTarget)).Items);

        Assert.Equal(ticket, item.Row.TicketId);
        Assert.Equal("Ada Lovelace", item.Row.CandidateName);
        Assert.Equal("Staff Nurse", item.Row.JobTitle);
        Assert.Equal("Phone screen", item.Row.StageName);
        Assert.NotNull(item.Row.Signals);
    }

    [Fact]
    public async Task Mine_KeepsTicketsAssignedToMeOrOnJobsIRun_AndTheCountsFollow()
    {
        var world = SeedWorld();
        var me = SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates);
        var otherJob = SeedJob(world, title: "Someone else's");
        SetRecruiter(world.JobId, me);
        var onMyJob = SeedTicket(world, daysInStage: 6);
        var assigned = SeedTicket(world, jobId: otherJob, daysInStage: 7);
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == assigned).AssignedToUserId = me;
            context.SaveChanges();
        }

        SeedTicket(world, jobId: otherJob, daysInStage: 8);                              // theirs

        Assert.Equal(3, await CountOf(QueueKindConstants.PastTarget));
        Assert.Equal(2, await CountOf(QueueKindConstants.PastTarget, mine: true));
        Assert.Equal([assigned, onMyJob], await Ids(QueueKindConstants.PastTarget, new QueueListQueryModel { Mine = true }));
        Assert.True((await Queues().GetCounts(mine: true)).Mine);
        await AssertCountsEqualLists(mine: true);
        await AssertCountsEqualLists(mine: false);
    }

    [Fact]
    public async Task AClientScope_KeepsOnlyThatClientsTickets()
    {
        var world = SeedWorld();
        SignInAsAdmin();
        var otherJob = SeedJob(world, title: "Other");
        var (clientId, _) = SeedClientWithFacility("Mercy Health", "Mercy North", world.JobId);
        var mercy = SeedTicket(world, daysInStage: 6);
        SeedTicket(world, jobId: otherJob, daysInStage: 6);

        Assert.Equal([mercy], await Ids(QueueKindConstants.PastTarget, new QueueListQueryModel { ClientId = clientId }));
        Assert.Equal(1, await CountOf(QueueKindConstants.PastTarget, clientId: clientId));
        Assert.Equal(2, await CountOf(QueueKindConstants.PastTarget));
        await AssertCountsEqualLists(clientId: clientId);
    }

    [Fact]
    public async Task TheCounts_ListEveryQueueInDisplayOrder_AndNoPinnedViewsByDefault()
    {
        SeedWorld();
        SignInAsAdmin();

        var counts = await Queues().GetCounts();

        Assert.Equal(QueueService.Order, counts.Items.Select(x => x.Kind));
        Assert.All(counts.Items, x => Assert.Equal(0, x.Count));
        Assert.Empty(counts.Pinned);
        Assert.False(counts.Mine);
        Assert.Equal(Now, counts.GeneratedAt);
    }

    // ---------- visibility ----------

    [Fact]
    public async Task Visibility_AConfidentialJobIsLeftOutForSomeoneWhoCannotSeeIt_InCountsAndLists()
    {
        var world = SeedWorld();
        var secret = SeedJob(world, confidential: true, title: "Secret");
        var open = SeedTicket(world, daysInStage: 6);
        var hidden = SeedTicket(world, jobId: secret, daysInStage: 6);

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        Assert.Equal([open], await Ids(QueueKindConstants.PastTarget));
        Assert.Equal(1, await CountOf(QueueKindConstants.PastTarget));
        await AssertCountsEqualLists();

        SignInAsAdmin();
        Assert.Equal(2, (await Ids(QueueKindConstants.PastTarget)).Count);
        Assert.Contains(hidden, await Ids(QueueKindConstants.PastTarget));
        Assert.Equal(2, await CountOf(QueueKindConstants.PastTarget));
    }

    [Fact]
    public async Task Visibility_TheQueuesTheBoardWouldHide_AreHiddenInEveryRule()
    {
        var world = SeedWorld();
        var admin = SignInAsAdmin();
        var secret = SeedJob(world, confidential: true, title: "Secret");
        var type = SeedType("RN licence");
        var interview = AddStage(world, "Interview", StageMilestoneConstants.Interview);

        SeedTicketAt(world, Now.AddHours(-50), jobId: secret);
        Submit(SeedTicket(world, jobId: secret), SubmittalStatusConstants.Sent, 100);
        SeedTicket(world, jobId: secret, daysInStage: 9);
        SeedTicket(world, interview, jobId: secret, daysInStage: 3);
        SeedPanel(SeedTicket(world, jobId: secret), Now.AddDays(-3), [admin]);
        var hiredSecret = SeedTicketAt(world, Now.AddDays(-90), stageId: world.HiredStageId, jobId: secret);
        SeedAssignment(hiredSecret, Today.AddDays(-70), Today.AddDays(5));
        var startingSecret = SeedJob(world, confidential: true, title: "Secret three");
        Require(startingSecret, type);
        SeedAssignment(SeedTicketAt(world, Now.AddDays(-20), stageId: world.HiredStageId, jobId: startingSecret), Today.AddDays(5), Today.AddDays(90));
        var credentialsSecret = SeedJob(world, confidential: true, title: "Secret two");
        var candidate = SeedCandidate("Cora", "Secret");
        SetEmail(candidate, "cora@example.com");
        SeedTicket(world, jobId: credentialsSecret, candidateId: candidate);
        Give("cora@example.com", type, expiresOn: Today.AddDays(4));

        Assert.True(await CountOf(QueueKindConstants.EndingSoon) > 0);
        Assert.True(await CountOf(QueueKindConstants.ClearToStart) > 0);
        Assert.All(QueueService.Order, kind => Assert.True(CountOf(kind).Result > 0 || kind == QueueKindConstants.CredentialsExpiring, kind.ToString()));

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates);
        var counts = await Queues().GetCounts();
        Assert.All(counts.Items, x => Assert.Equal(0, x.Count));
        await AssertCountsEqualLists();
    }

    [Fact]
    public async Task WithoutViewCandidates_CredentialsAndEndingSoonAreLeftOutOfTheCounts_AndNotFound()
    {
        var world = SeedWorld();
        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var placed = SeedTicketAt(world, Now.AddDays(-90), stageId: world.HiredStageId);
        SeedAssignment(placed, Today.AddDays(-70), Today.AddDays(5));
        var starting = SeedJob(world);
        Require(starting, SeedType("BLS"));
        SeedAssignment(SeedTicketAt(world, Now.AddDays(-20), stageId: world.HiredStageId, jobId: starting), Today.AddDays(5), Today.AddDays(90));

        var counts = await Queues().GetCounts();

        Assert.Equal(
            [QueueKindConstants.NotContacted, QueueKindConstants.AwaitingClient, QueueKindConstants.PastTarget, QueueKindConstants.InterviewsNotScheduled, QueueKindConstants.FeedbackOwed],
            counts.Items.Select(x => x.Kind));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Page(QueueKindConstants.EndingSoon));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Page(QueueKindConstants.CredentialsExpiring));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Page(QueueKindConstants.ClearToStart));
    }

    [Fact]
    public async Task AnUnknownQueue_IsNotFound()
    {
        SeedWorld();
        SignInAsAdmin();

        await Assert.ThrowsAsync<KeyNotFoundException>(() => Page((QueueKindConstants)99));
    }

    // ---------- pinned saved views ----------

    [Fact]
    public async Task APinnedView_IsACustomQueue_OfItsOwnersTicketsByStageClock_WithItsOwnCount()
    {
        var world = SeedWorld();
        var me = SignInAsAdmin();
        var otherJob = SeedJob(world, title: "Other");
        var inView = SeedTicket(world, daysInStage: 6);
        var inViewFresh = SeedTicket(world, world.NoTargetStageId, daysInStage: 1);
        SeedTicket(world, jobId: otherJob, daysInStage: 6);
        var view = SeedJobView(world.JobId, SavedViewShareScopeConstants.Private, me, "Staff nurses");
        SeedJobView(world.JobId, SavedViewShareScopeConstants.Private, me, "Not pinned");
        Pin(view, true);

        var counts = await Queues().GetCounts();
        var page = await Queues().ListSavedView(view, new QueueListQueryModel { PageSize = 50 });

        var pinned = Assert.Single(counts.Pinned);
        Assert.Equal(view, pinned.SavedViewId);
        Assert.Equal("Staff nurses", pinned.Name);
        Assert.Equal(2, pinned.Count);
        Assert.Equal(pinned.Count, page.Items.Count);
        Assert.Equal([inView, inViewFresh], page.Items.Select(x => x.Row.TicketId));
        Assert.Equal(Now.AddDays(-6).AddDays(4), page.Items[0].DueAt);
        Assert.Null(page.Items[1].DueAt);
    }

    [Fact]
    public async Task APinnedView_IsNotFound_ForSomeoneElse_AnUnpinnedView_AndAMissingOne()
    {
        var world = SeedWorld();
        var owner = SignInAsAdmin();
        SeedTicket(world);
        var shared = SeedJobView(world.JobId, SavedViewShareScopeConstants.Tenant, owner, "Shared");
        var unpinned = SeedJobView(world.JobId, SavedViewShareScopeConstants.Tenant, owner, "Unpinned");
        Pin(shared, true);

        Assert.Single((await Queues().ListSavedView(shared, new QueueListQueryModel())).Items);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Queues().ListSavedView(unpinned, new QueueListQueryModel()));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Queues().ListSavedView(Guid.NewGuid(), new QueueListQueryModel()));

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Queues().ListSavedView(shared, new QueueListQueryModel()));
        Assert.Empty((await Queues().GetCounts()).Pinned);
    }

    [Fact]
    public async Task APinnedView_IsStillLimitedByWhatTheViewerMaySee()
    {
        var world = SeedWorld();
        var secret = SeedJob(world, confidential: true, title: "Secret");
        SeedTicket(world, jobId: secret);
        var viewer = SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var view = SeedJobView(secret, SavedViewShareScopeConstants.Private, viewer, "Secret jobs");
        Pin(view, true);

        Assert.Equal(0, Assert.Single((await Queues().GetCounts()).Pinned).Count);
        Assert.Empty((await Queues().ListSavedView(view, new QueueListQueryModel())).Items);
    }

    private void Pin(Guid savedViewId, bool pinned)
    {
        using var context = OpenTenantContext();
        context.SavedView.Single(x => x.Id == savedViewId).QueuePinned = pinned;
        context.SaveChanges();
    }
}
