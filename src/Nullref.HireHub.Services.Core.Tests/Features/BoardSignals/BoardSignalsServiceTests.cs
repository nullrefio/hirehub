using System.Text.Json;
using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Models;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>
/// Chunk 52a -- BoardSignalsService.ListSignals, one positive and one absent case per field, then the permission gates. The caller is an
/// Admin unless a test signs in as someone else. The clock is passed in (<see cref="BoardSignalsTestBase.Now"/>).
/// </summary>
public class BoardSignalsServiceTests : BoardSignalsTestBase
{
    // ---- the set of tickets

    [Fact]
    public async Task NoTickets_ReturnsAnEmptyList()
    {
        SignInAsAdmin();

        Assert.Empty((await BuildService().ListSignals(Now)).Items);
    }

    [Fact]
    public async Task OneRowPerVisibleTicket_KeyedByTicketId()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var a = SeedTicket(world);
        var b = SeedTicket(world, world.HiredStageId);
        var c = SeedTicket(world, world.OnHoldStageId);

        var items = (await BuildService().ListSignals(Now)).Items;

        Assert.Equal(new[] { a, b, c }.OrderBy(x => x), items.Select(x => x.TicketId).OrderBy(x => x));
    }

    [Fact]
    public async Task DeletedTicketsHaveNoRow()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var kept = SeedTicket(world);
        var deleted = SeedTicket(world);
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == deleted).IsDeleted = true;
            context.SaveChanges();
        }

        Assert.Equal(kept, Assert.Single((await BuildService().ListSignals(Now)).Items).TicketId);
    }

    [Fact]
    public async Task SignalsAndBoard_ReturnTheSameTickets_ForEveryKindOfViewer()
    {
        var world = SeedWorld();
        var openJob = SeedJob(world, title: "Open");
        var grantedJob = SeedJob(world, title: "Granted");
        var secretJob = SeedJob(world, confidential: true, title: "Secret");
        var grantedSecretJob = SeedJob(world, confidential: true, title: "Secret granted");
        foreach (var job in new[] { world.JobId, openJob, grantedJob, secretJob, grantedSecretJob })
            SeedTicket(world, jobId: job);

        var viewers = new List<Guid>
        {
            SignInAsAdmin(),
            SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard),                                         // tenant-wide board, no confidential access
            SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewConfidentialJobs),
            SignInAsUserWithPermissions(),                                                                            // job-scoped only
            SignInAsUserWithPermissions(),
        };
        GrantJobRole(grantedJob, viewers[3]);
        GrantJobRole(grantedSecretJob, viewers[3]);
        GrantJobRole(openJob, viewers[4]);

        var counts = new List<int>();
        foreach (var viewer in viewers)
        {
            SignInAs(viewer);
            var board = (await GetTicketService().ListBoard()).Items.Select(x => x.Id).OrderBy(x => x).ToList();
            var signals = (await BuildService().ListSignals(Now)).Items.Select(x => x.TicketId).OrderBy(x => x).ToList();

            Assert.Equal(board, signals);
            counts.Add(signals.Count);
        }

        Assert.Equal(new[] { 5, 3, 5, 2, 1 }, counts);
    }

    [Fact]
    public async Task ConfidentialJobTicket_IsHiddenFromAViewerWithoutAccess_AndFlaggedForOneWithAccess()
    {
        var world = SeedWorld(confidentialJob: true);
        var ticket = SeedTicket(world);

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        Assert.Empty((await BuildService().ListSignals(Now)).Items);

        SignInAsAdmin();
        Assert.True((await SignalsFor(ticket)).JobIsConfidential);
    }

    // ---- stage time

    [Fact]
    public async Task StageTime_TargetAndState_ArePopulatedForAnActiveStage()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world, daysInStage: 5); // target 4: 4 <= 5 <= 6 -> AtTarget

        var signals = await SignalsFor(ticket);

        Assert.Equal(5, signals.DaysInStage);
        Assert.Equal(4, signals.TargetDays);
        Assert.Equal(BoardStageTimeStateConstants.AtTarget, signals.StageTimeState);
    }

    [Theory]
    [InlineData(3, BoardStageTimeStateConstants.Within)]
    [InlineData(4, BoardStageTimeStateConstants.AtTarget)]
    [InlineData(6, BoardStageTimeStateConstants.AtTarget)]
    [InlineData(7, BoardStageTimeStateConstants.Over)]
    public async Task StageTime_BoundariesAroundTheTarget(int days, BoardStageTimeStateConstants expected)
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world, daysInStage: days);

        var signals = await SignalsFor(ticket);

        Assert.Equal(expected, signals.StageTimeState);
        Assert.Equal(days, signals.DaysInStage);
    }

    [Fact]
    public async Task StageTime_StageWithoutATarget_IsNoTarget_AndTargetDaysIsNull()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world, world.NoTargetStageId, daysInStage: 40);

        var signals = await SignalsFor(ticket);

        Assert.Null(signals.TargetDays);
        Assert.Equal(BoardStageTimeStateConstants.NoTarget, signals.StageTimeState);
        Assert.Equal(40, signals.DaysInStage);
    }

    [Theory]
    [InlineData("hired")]
    [InlineData("rejected")]
    [InlineData("onhold")]
    public async Task StageTime_TerminalAndOnHoldStages_AreNoTargetEvenWithATarget(string which)
    {
        SignInAsAdmin();
        SetHideClosedAfterDays(null); // a 40-day-old closed card would otherwise be auto-hidden (Chunk 52c)
        var world = SeedWorld();
        var stage = which switch { "hired" => world.HiredStageId, "rejected" => world.RejectedStageId, _ => world.OnHoldStageId };
        var ticket = SeedTicket(world, stage, daysInStage: 40);

        var signals = await SignalsFor(ticket);

        Assert.Equal(BoardStageTimeStateConstants.NoTarget, signals.StageTimeState);
        Assert.Equal(4, signals.TargetDays); // the stage's own target is still reported
    }

    [Fact]
    public async Task StageTime_AgreesWithTheSlaReport_OnDaysAndOnStalled()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var stalled = SeedTicket(world);
        var fresh = SeedTicket(world);
        var now = DateTime.UtcNow;
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == stalled).CurrentStageEnteredAt = now.AddDays(-5.5);
            context.Ticket.Single(x => x.Id == fresh).CurrentStageEnteredAt = now.AddDays(-1.5);
            context.SaveChanges();
        }

        var report = await GetService<AnalyticsService>(GetJobAuthorizationService()).GetTimeInStage(world.JobId);
        var signals = (await BuildService().ListSignals(DateTime.UtcNow)).Items;

        var reported = Assert.Single(report.StalledTickets);
        Assert.Equal(stalled, reported.TicketId);
        Assert.Equal(reported.DaysInStage, signals.Single(x => x.TicketId == stalled).DaysInStage);
        Assert.Equal(BoardStageTimeStateConstants.AtTarget, signals.Single(x => x.TicketId == stalled).StageTimeState);
        Assert.Equal(1, signals.Single(x => x.TicketId == fresh).DaysInStage);
        Assert.Equal(BoardStageTimeStateConstants.Within, signals.Single(x => x.TicketId == fresh).StageTimeState);
    }

    // ---- interview, slot offer, candidate's move

    [Fact]
    public async Task NextInterview_IsTheEarliestUpcomingScheduledPanel_AndNullOtherwise()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        SeedPanel(ticket, Now.AddDays(3));
        SeedPanel(ticket, Now.AddHours(5));
        SeedPanel(ticket, Now.AddHours(-1.5)); // started 90 minutes ago: still within the two-hour grace
        SeedPanel(ticket, Now.AddHours(-3));   // too old
        SeedPanel(ticket, Now.AddHours(1), status: InterviewPanelStatusConstants.Cancelled);

        Assert.Equal(Now.AddHours(-1.5), (await SignalsFor(ticket)).NextInterviewStart);
    }

    [Fact]
    public async Task NextInterview_IsNull_WhenOnlyCancelledOrOldPanelsExist()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var none = SeedTicket(world);
        var old = SeedTicket(world);
        var cancelled = SeedTicket(world);
        SeedPanel(old, Now.AddHours(-2.5));
        SeedPanel(cancelled, Now.AddHours(1), status: InterviewPanelStatusConstants.Cancelled);

        Assert.Null((await SignalsFor(none)).NextInterviewStart);
        Assert.Null((await SignalsFor(old)).NextInterviewStart);
        Assert.Null((await SignalsFor(cancelled)).NextInterviewStart);
    }

    [Fact]
    public async Task SlotOffer_EarliestOpenUnexpiredExpiry_AndPendingActionIsScheduleInterview()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        SeedSlotOffer(ticket, Now.AddDays(2));
        SeedSlotOffer(ticket, Now.AddHours(6));
        SeedSlotOffer(ticket, Now.AddHours(1), InterviewSlotOfferStatusConstants.Cancelled);
        SeedSlotOffer(ticket, Now.AddHours(-1)); // open but lapsed

        var signals = await SignalsFor(ticket);

        Assert.Equal(Now.AddHours(6), signals.SlotOfferExpiresAt);
        Assert.Equal(CandidatePendingActionKindConstants.ScheduleInterview, signals.PendingCandidateAction);
    }

    [Fact]
    public async Task SlotOffer_IsNullAndNoPendingAction_WhenNothingIsOpen()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var lapsed = SeedTicket(world);
        var fulfilled = SeedTicket(world);
        SeedSlotOffer(lapsed, Now.AddMinutes(-1));
        SeedSlotOffer(fulfilled, Now.AddDays(1), InterviewSlotOfferStatusConstants.Fulfilled);

        foreach (var ticket in new[] { lapsed, fulfilled })
        {
            var signals = await SignalsFor(ticket);
            Assert.Null(signals.SlotOfferExpiresAt);
            Assert.Null(signals.PendingCandidateAction);
        }
    }

    [Fact]
    public async Task PendingAction_ExtendedOfferWithAToken_IsRespondToOffer_AndSlotOfferWinsWhenBoth()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var offerOnly = SeedTicket(world);
        var both = SeedTicket(world);
        SeedOffer(offerOnly, OfferStatusConstants.Extended, Now.AddDays(30), token: "tok-a");
        SeedOffer(both, OfferStatusConstants.Extended, Now.AddDays(30), token: "tok-b");
        SeedSlotOffer(both, Now.AddDays(1));

        Assert.Equal(CandidatePendingActionKindConstants.RespondToOffer, (await SignalsFor(offerOnly)).PendingCandidateAction);
        Assert.Equal(CandidatePendingActionKindConstants.ScheduleInterview, (await SignalsFor(both)).PendingCandidateAction);
    }

    [Fact]
    public async Task PendingAction_IsNull_ForAnOfferWithoutAToken_ADraftOffer_AndAClosedTicket()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var noToken = SeedTicket(world);
        var draft = SeedTicket(world);
        var hired = SeedTicket(world, world.HiredStageId);
        SeedOffer(noToken, OfferStatusConstants.Extended, Now.AddDays(30), token: null);
        SeedOffer(draft, OfferStatusConstants.Draft, Now.AddDays(30), token: "tok-c");
        SeedOffer(hired, OfferStatusConstants.Extended, Now.AddDays(30), token: "tok-d");
        SeedSlotOffer(hired, Now.AddDays(1));

        foreach (var ticket in new[] { noToken, draft, hired })
            Assert.Null((await SignalsFor(ticket)).PendingCandidateAction);
        Assert.Null((await SignalsFor(hired)).SlotOfferExpiresAt);
    }

    [Fact]
    public async Task PendingAction_OnHoldTicketsStillCount()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world, world.OnHoldStageId);
        SeedSlotOffer(ticket, Now.AddDays(1));

        Assert.Equal(CandidatePendingActionKindConstants.ScheduleInterview, (await SignalsFor(ticket)).PendingCandidateAction);
    }

    // ---- offer

    [Fact]
    public async Task Offer_LatestByCreationTime_StatusAndStartDate()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        SeedOffer(ticket, OfferStatusConstants.Declined, new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc));
        await Task.Delay(20);
        SeedOffer(ticket, OfferStatusConstants.Extended, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), token: "t");

        var signals = await SignalsFor(ticket);

        Assert.Equal(OfferStatusConstants.Extended, signals.OfferStatus);
        Assert.Equal(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), signals.OfferStartDate);
    }

    [Fact]
    public async Task Offer_IsNull_WhenTheTicketHasNone()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);

        var signals = await SignalsFor(ticket);

        Assert.Null(signals.OfferStatus);
        Assert.Null(signals.OfferStartDate);
    }

    [Fact]
    public async Task Offer_TheAmountIsNeverSent_ToAnyone()
    {
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        SeedOffer(ticket, OfferStatusConstants.Approved, Now.AddDays(30), amount: 987654.32m);

        // Admin holds every permission, including any offer permission there is.
        SignInAsAdmin();
        var json = JsonSerializer.Serialize(await BuildService().ListSignals(Now));

        Assert.DoesNotContain("987654", json);
        Assert.DoesNotContain(typeof(BoardCardSignalsModel).GetProperties(), p =>
            p.Name.Contains("Compensation", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Amount", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Salary", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Offer_StatusIsVisibleToAnyoneWhoCanSeeTheBoard()
    {
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        SeedOffer(ticket, OfferStatusConstants.PendingApproval, Now.AddDays(30));

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);

        Assert.Equal(OfferStatusConstants.PendingApproval, (await SignalsFor(ticket)).OfferStatus);
    }

    // ---- feedback

    [Fact]
    public async Task Feedback_ExpectedAndSubmitted_CountInterviewersOfEndedPanelsWithAKit()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        var (ivy, jo, kim) = (SeedUser("Ivy"), SeedUser("Jo"), SeedUser("Kim"));
        var panel = SeedPanel(ticket, Now.AddHours(-3), [ivy, jo]);
        SeedPanel(ticket, Now.AddDays(1), [kim]);                       // not ended: not expected yet
        SeedPanel(ticket, Now.AddHours(-5), [kim], withKit: false);     // no kit: nothing to submit
        SeedScorecard(panel.KitId!.Value, ivy, ScorecardRatingConstants.Yes);
        SeedScorecard(panel.KitId!.Value, jo, ScorecardRatingConstants.Yes, ScorecardSubmissionStatusConstants.Draft); // a draft is not submitted

        var signals = await SignalsFor(ticket);

        Assert.Equal(2, signals.FeedbackExpected);
        Assert.Equal(1, signals.FeedbackSubmitted);
    }

    [Fact]
    public async Task Feedback_IsNull_WhenNoPanelHasEndedWithAKit()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var noPanel = SeedTicket(world);
        var upcoming = SeedTicket(world);
        var noKit = SeedTicket(world);
        SeedPanel(upcoming, Now.AddDays(1), [SeedUser("Ivy")]);
        SeedPanel(noKit, Now.AddHours(-30), [SeedUser("Jo")], withKit: false);

        foreach (var ticket in new[] { noPanel, upcoming, noKit })
        {
            var signals = await SignalsFor(ticket);
            Assert.Null(signals.FeedbackExpected);
            Assert.Null(signals.FeedbackSubmitted);
            Assert.False(signals.FeedbackOverdue);
        }
    }

    [Fact]
    public async Task FeedbackOverdue_TrueOnceTheReminderDelayHasPassedWithAnInterviewerMissing()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var overdue = SeedTicket(world);
        var notYet = SeedTicket(world);
        var complete = SeedTicket(world);
        var (ivy, jo) = (SeedUser("Ivy"), SeedUser("Jo"));
        SeedPanel(overdue, Now.AddHours(-26), [ivy]);      // ended 25h ago; the default delay is 24h
        SeedPanel(notYet, Now.AddHours(-23), [ivy]);       // ended 22h ago
        var done = SeedPanel(complete, Now.AddHours(-48), [jo]);
        SeedScorecard(done.KitId!.Value, jo, ScorecardRatingConstants.No);

        Assert.True((await SignalsFor(overdue)).FeedbackOverdue);
        Assert.False((await SignalsFor(notYet)).FeedbackOverdue);
        Assert.False((await SignalsFor(complete)).FeedbackOverdue);
    }

    [Fact]
    public async Task FeedbackOverdue_FollowsTheCompanysReminderDelay()
    {
        SignInAsAdmin();
        using (var context = OpenTenantContext())
        {
            context.Company.Add(new TenantEntity.Company { Name = "Acme", FeedbackReminderAfterHours = 2 });
            context.SaveChanges();
        }
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        SeedPanel(ticket, Now.AddHours(-4.5), [SeedUser("Ivy")]); // ended 3.5h ago, delay 2h

        Assert.True((await SignalsFor(ticket)).FeedbackOverdue);
    }

    [Fact]
    public async Task FeedbackOverdue_IsFalseOnAClosedTicket_ButTheCountsRemain()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world, world.RejectedStageId);
        SeedPanel(ticket, Now.AddHours(-50), [SeedUser("Ivy")]);

        var signals = await SignalsFor(ticket);

        Assert.False(signals.FeedbackOverdue);
        Assert.Equal(1, signals.FeedbackExpected);
        Assert.Equal(0, signals.FeedbackSubmitted);
    }

    [Fact]
    public async Task FeedbackRemindersSent_IsTheHighestReminderNumberAcrossThePanels()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        var none = SeedTicket(world);
        var ivy = SeedUser("Ivy");
        var first = SeedPanel(ticket, Now.AddHours(-30), [ivy]);
        var second = SeedPanel(ticket, Now.AddHours(-90), [ivy]);
        using (var context = OpenTenantContext())
        {
            context.FeedbackReminder.AddRange(
                new TenantEntity.FeedbackReminder { InterviewPanelId = first.PanelId, UserId = ivy, ReminderNumber = 1, SentAt = Now.AddHours(-6) },
                new TenantEntity.FeedbackReminder { InterviewPanelId = second.PanelId, UserId = ivy, ReminderNumber = 1, SentAt = Now.AddHours(-66) },
                new TenantEntity.FeedbackReminder { InterviewPanelId = second.PanelId, UserId = ivy, ReminderNumber = 2, SentAt = Now.AddHours(-18) });
            context.SaveChanges();
        }

        Assert.Equal(2, (await SignalsFor(ticket)).FeedbackRemindersSent);
        Assert.Equal(0, (await SignalsFor(none)).FeedbackRemindersSent);
    }

    // ---- scorecard tally and its permission gates

    private (Guid Ticket, Guid Kit, Guid Ivy) SeedTicketWithVotes(World world, params ScorecardRatingConstants[] votes)
    {
        var ticket = SeedTicket(world);
        var interviewers = votes.Select((_, i) => SeedUser($"Voter{i}")).ToList();
        var panel = SeedPanel(ticket, Now.AddHours(-3), interviewers);
        for (var i = 0; i < votes.Length; i++)
            SeedScorecard(panel.KitId!.Value, interviewers[i], votes[i]);
        return (ticket, panel.KitId!.Value, interviewers.FirstOrDefault());
    }

    [Fact]
    public async Task Tally_StrongYesCountsAsYes_StrongNoCountsAsNo()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (ticket, _, _) = SeedTicketWithVotes(world,
            ScorecardRatingConstants.StrongYes, ScorecardRatingConstants.Yes, ScorecardRatingConstants.No, ScorecardRatingConstants.StrongNo, ScorecardRatingConstants.StrongNo);

        var signals = await SignalsFor(ticket);

        Assert.Equal(2, signals.ScorecardYesCount);
        Assert.Equal(3, signals.ScorecardNoCount);
    }

    [Fact]
    public async Task Tally_IsNull_WhenThereAreNoSubmittedScorecards()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        var draftOnly = SeedTicket(world);
        var panel = SeedPanel(draftOnly, Now.AddHours(-3), [SeedUser("Ivy")]);
        SeedScorecard(panel.KitId!.Value, SeedUser("Drafter"), ScorecardRatingConstants.Yes, ScorecardSubmissionStatusConstants.Draft);

        Assert.Null((await SignalsFor(ticket)).ScorecardYesCount);
        var signals = await SignalsFor(draftOnly);
        Assert.Null(signals.ScorecardYesCount);
        Assert.Null(signals.ScorecardNoCount);
    }

    [Fact]
    public async Task Tally_IsNull_WithoutViewScorecards_EvenForABoardViewer()
    {
        var world = SeedWorld();
        var (ticket, _, _) = SeedTicketWithVotes(world, ScorecardRatingConstants.Yes, ScorecardRatingConstants.No);

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var without = await SignalsFor(ticket);
        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewScorecards);
        var with = await SignalsFor(ticket);

        Assert.Null(without.ScorecardYesCount);
        Assert.Null(without.ScorecardNoCount);
        Assert.Equal(1, with.ScorecardYesCount);
        Assert.Equal(1, with.ScorecardNoCount);
    }

    [Fact]
    public async Task Tally_IsNull_ForAnInterviewerWhoHasNotSubmitted_AndAppearsOnceTheySubmit()
    {
        var world = SeedWorld();
        var (ticket, kit, _) = SeedTicketWithVotes(world, ScorecardRatingConstants.Yes, ScorecardRatingConstants.StrongYes);
        var viewer = SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewScorecards);
        using (var context = OpenTenantContext())
        {
            var panelId = context.InterviewKit.Single(x => x.Id == kit).InterviewPanelId;
            context.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = panelId, UserId = viewer });
            context.SaveChanges();
        }

        var before = await SignalsFor(ticket);
        SeedScorecard(kit, viewer, ScorecardRatingConstants.No, ScorecardSubmissionStatusConstants.Draft);
        var withDraft = await SignalsFor(ticket);
        using (var context = OpenTenantContext())
        {
            context.ScorecardSubmission.Single(x => x.InterviewerUserId == viewer).Status = ScorecardSubmissionStatusConstants.Submitted;
            context.SaveChanges();
        }
        var after = await SignalsFor(ticket);

        Assert.Null(before.ScorecardYesCount);
        Assert.Null(before.ScorecardNoCount);
        Assert.Null(withDraft.ScorecardYesCount);
        Assert.Equal(2, after.ScorecardYesCount);
        Assert.Equal(1, after.ScorecardNoCount);
    }

    [Fact]
    public async Task Tally_ADifferentInterviewersNonSubmissionDoesNotHideItFromThisViewer()
    {
        var world = SeedWorld();
        var (ticket, _, _) = SeedTicketWithVotes(world, ScorecardRatingConstants.Yes);
        var otherTicket = SeedTicket(world);
        SeedPanel(otherTicket, Now.AddHours(-3), [SeedUser("Waiting")]); // someone else has not submitted on ANOTHER ticket

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewScorecards);

        Assert.Equal(1, (await SignalsFor(ticket)).ScorecardYesCount);
    }

    // ---- unread, notes, other applications

    private (Guid ViewerParty, Guid OtherParty) SeedParties(Guid viewerUserId)
    {
        using var context = OpenTenantContext();
        var viewer = new TenantEntity.Party { StaffUserId = viewerUserId };
        var other = new TenantEntity.Party { CandidateEmail = $"{Guid.NewGuid():N}@candidate.test" };
        context.Party.AddRange(viewer, other);
        context.SaveChanges();
        return (viewer.Id, other.Id);
    }

    private Guid SeedConversation(Guid ticketId, Guid viewerParty, Guid otherParty, int fromOther, DateTime? viewerLastRead = null, bool archived = false, int fromViewer = 0)
    {
        using var context = OpenTenantContext();
        var conversation = new TenantEntity.Conversation { TicketId = ticketId, Subject = "Hello", LastMessageTimestamp = Now };
        conversation.ParticipantList.Add(new TenantEntity.ConversationParticipant { PartyId = viewerParty, LastReadTimestamp = viewerLastRead, IsArchived = archived });
        conversation.ParticipantList.Add(new TenantEntity.ConversationParticipant { PartyId = otherParty });
        for (var i = 0; i < fromOther; i++)
            conversation.MessageList.Add(new TenantEntity.Message { SenderPartyId = otherParty, Body = "hi", SentTimestamp = Now.AddMinutes(-60 + i) });
        for (var i = 0; i < fromViewer; i++)
            conversation.MessageList.Add(new TenantEntity.Message { SenderPartyId = viewerParty, Body = "reply", SentTimestamp = Now.AddMinutes(-30 + i) });
        context.Conversation.Add(conversation);
        context.SaveChanges();
        return conversation.Id;
    }

    [Fact]
    public async Task Unread_CountsOtherPeoplesMessagesNewerThanMyLastRead_ForMeOnly()
    {
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        var me = SignInAsAdmin();
        var (myParty, theirParty) = SeedParties(me);
        // Three messages from them at minutes -60, -59 and -58 (plus two of mine, which never count); I last read at -59.5.
        SeedConversation(ticket, myParty, theirParty, fromOther: 3, viewerLastRead: Now.AddMinutes(-59.5), fromViewer: 2);

        var mine = await SignalsFor(ticket);

        Assert.Equal(2, mine.UnreadMessageCount); // the -59 and -58 messages are newer than my last read; -60 is read
    }

    [Fact]
    public async Task Unread_IsZero_ForSomeoneElse_WhoIsNotInTheConversation()
    {
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        var me = SignInAsAdmin();
        var (myParty, theirParty) = SeedParties(me);
        SeedConversation(ticket, myParty, theirParty, fromOther: 3);

        SignInAsAdmin(); // a different staff user, no party at all

        Assert.Equal(0, (await SignalsFor(ticket)).UnreadMessageCount);
    }

    [Fact]
    public async Task Unread_IsZero_WhenEverythingIsRead_Archived_OrDeleted()
    {
        var world = SeedWorld();
        var read = SeedTicket(world);
        var archived = SeedTicket(world);
        var deleted = SeedTicket(world);
        var me = SignInAsAdmin();
        var (myParty, theirParty) = SeedParties(me);
        SeedConversation(read, myParty, theirParty, fromOther: 2, viewerLastRead: Now);
        SeedConversation(archived, myParty, theirParty, fromOther: 2, archived: true);
        var conversation = SeedConversation(deleted, myParty, theirParty, fromOther: 2);
        using (var context = OpenTenantContext())
        {
            foreach (var message in context.Message.Where(x => x.ConversationId == conversation))
                message.IsDeleted = true;
            context.SaveChanges();
        }

        foreach (var ticket in new[] { read, archived, deleted })
            Assert.Equal(0, (await SignalsFor(ticket)).UnreadMessageCount);
    }

    [Fact]
    public async Task Unread_SumsAcrossTheTicketsConversations()
    {
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        var other = SeedTicket(world);
        var me = SignInAsAdmin();
        var (myParty, theirParty) = SeedParties(me);
        SeedConversation(ticket, myParty, theirParty, fromOther: 2);
        SeedConversation(ticket, myParty, theirParty, fromOther: 1);
        SeedConversation(other, myParty, theirParty, fromOther: 4);

        Assert.Equal(3, (await SignalsFor(ticket)).UnreadMessageCount);
        Assert.Equal(4, (await SignalsFor(other)).UnreadMessageCount);
    }

    [Fact]
    public async Task Notes_CountTheCandidatesNotes()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var withNotes = SeedTicket(world);
        var withoutNotes = SeedTicket(world, candidateId: SeedCandidate());
        using (var context = OpenTenantContext())
        {
            context.CandidateNote.AddRange(
                new TenantEntity.CandidateNote { CandidateId = world.CandidateId, AuthorUserId = Guid.NewGuid(), Body = "a" },
                new TenantEntity.CandidateNote { CandidateId = world.CandidateId, AuthorUserId = Guid.NewGuid(), Body = "b" });
            context.SaveChanges();
        }

        Assert.Equal(2, (await SignalsFor(withNotes)).NoteCount);
        Assert.Equal(0, (await SignalsFor(withoutNotes)).NoteCount);
    }

    [Fact]
    public async Task OtherActiveApplications_CountTheCandidatesOtherLiveTickets()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var jobB = SeedJob(world);
        var jobC = SeedJob(world);
        var jobD = SeedJob(world);
        var jobE = SeedJob(world);
        var main = SeedTicket(world);
        SeedTicket(world, jobId: jobB);                                   // live: counts
        SeedTicket(world, world.NoTargetStageId, jobId: jobC);            // live (Active, no target): counts
        SeedTicket(world, world.RejectedStageId, jobId: jobD);            // closed: no
        SeedTicket(world, world.OnHoldStageId, jobId: jobE);              // on hold is not Active: no
        var loner = SeedTicket(world, candidateId: SeedCandidate());       // someone else's tickets never count

        Assert.Equal(2, (await SignalsFor(main)).OtherActiveApplicationCount);
        Assert.Equal(0, (await SignalsFor(loner)).OtherActiveApplicationCount);
    }

    [Fact]
    public async Task OtherActiveApplications_DoNotRevealATicketOnAJobTheViewerCannotSee()
    {
        var world = SeedWorld();
        var secret = SeedJob(world, confidential: true);
        var main = SeedTicket(world);
        SeedTicket(world, jobId: secret);

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var restricted = await SignalsFor(main);
        SignInAsAdmin();
        var admin = await SignalsFor(main);

        Assert.Equal(0, restricted.OtherActiveApplicationCount);
        Assert.Equal(1, admin.OtherActiveApplicationCount);
    }

    // ---- candidate and job facts

    [Fact]
    public async Task CandidateFacts_ResumeReferralAndTags()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var rich = SeedTicket(world);
        var bare = SeedTicket(world, candidateId: SeedCandidate());
        using (var context = OpenTenantContext())
        {
            var candidate = context.Candidate.Single(x => x.Id == world.CandidateId);
            candidate.ResumeUrl = "https://files.test/cv.pdf";
            candidate.ReferredByUserId = Guid.NewGuid();
            candidate.Tags = ["alpha", "beta", "gamma", "delta", "epsilon"];
            context.SaveChanges();
        }

        var signals = await SignalsFor(rich);
        var none = await SignalsFor(bare);

        Assert.True(signals.HasResume);
        Assert.True(signals.IsReferral);
        Assert.Equal(["alpha", "beta", "gamma"], signals.Tags);
        Assert.Equal(2, signals.TagOverflowCount);
        Assert.False(none.HasResume);
        Assert.False(none.IsReferral);
        Assert.Empty(none.Tags);
        Assert.Equal(0, none.TagOverflowCount);
    }

    [Fact]
    public async Task Tags_ExactlyThree_HaveNoOverflow()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        using (var context = OpenTenantContext())
        {
            context.Candidate.Single(x => x.Id == world.CandidateId).Tags = ["a", "b", "c"];
            context.SaveChanges();
        }

        var signals = await SignalsFor(ticket);

        Assert.Equal(3, signals.Tags.Count);
        Assert.Equal(0, signals.TagOverflowCount);
    }

    [Fact]
    public async Task JobFacts_ShiftStartDateSpecialtyAndConfidentiality()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var plain = SeedJob(world);
        var ticket = SeedTicket(world);
        var bare = SeedTicket(world, jobId: plain);
        using (var context = OpenTenantContext())
        {
            var job = context.Job.Single(x => x.Id == world.JobId);
            job.Shift = "Nights";
            job.StartDate = new DateTime(2026, 11, 15, 0, 0, 0, DateTimeKind.Utc);
            job.Specialty = "ICU";
            context.SaveChanges();
        }

        var signals = await SignalsFor(ticket);
        var none = await SignalsFor(bare);

        Assert.Equal("Nights", signals.JobShift);
        Assert.Equal(new DateTime(2026, 11, 15, 0, 0, 0, DateTimeKind.Utc), signals.JobStartDate);
        Assert.Equal("ICU", signals.JobSpecialty);
        Assert.False(signals.JobIsConfidential);
        Assert.Null(none.JobShift);
        Assert.Null(none.JobStartDate);
        Assert.Null(none.JobSpecialty);
    }

    // ---- flags

    [Fact]
    public async Task LegalHold_OpenHoldOnTheTicketOrItsJob_IsTrue_AClosedOrUnrelatedHoldIsNot()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var heldTicket = SeedTicket(world, jobId: SeedJob(world));
        var heldByJob = SeedTicket(world, jobId: world.JobId);
        var closed = SeedTicket(world, jobId: SeedJob(world));
        var free = SeedTicket(world, jobId: SeedJob(world));
        using (var context = OpenTenantContext())
        {
            context.LegalHold.AddRange(
                new TenantEntity.LegalHold { Scope = LegalHoldScopeConstants.Ticket, ScopeId = heldTicket, MatterRef = "M-1", OpenedByUserId = Guid.NewGuid() },
                new TenantEntity.LegalHold { Scope = LegalHoldScopeConstants.Job, ScopeId = world.JobId, MatterRef = "M-2", OpenedByUserId = Guid.NewGuid() },
                new TenantEntity.LegalHold { Scope = LegalHoldScopeConstants.Ticket, ScopeId = closed, MatterRef = "M-3", OpenedByUserId = Guid.NewGuid(), ClosedAt = Now.AddDays(-1) });
            context.SaveChanges();
        }

        Assert.True((await SignalsFor(heldTicket)).HasLegalHold);
        Assert.True((await SignalsFor(heldByJob)).HasLegalHold);
        Assert.False((await SignalsFor(closed)).HasLegalHold);
        Assert.False((await SignalsFor(free)).HasLegalHold);
    }

    private void SeedRun(Guid ticketId, DateTime at, params bool[] actionSucceeded)
    {
        using var context = OpenTenantContext();
        context.AutomationRun.Add(new TenantEntity.AutomationRun
        {
            AutomationRuleId = Guid.NewGuid(), TicketId = ticketId, TriggeredAt = at, ConditionPassed = true,
            TriggerKind = AutomationTriggerKindConstants.TicketCreated,
            ActionResults = actionSucceeded.Select(ok => new TenantEntity.AutomationRunActionResult { ActionKind = AutomationActionKindConstants.SendEmail, Succeeded = ok, Error = ok ? null : "boom" }).ToList(),
        });
        context.SaveChanges();
    }

    [Fact]
    public async Task AutomationFailed_LatestRunInTheLastSevenDaysHasAFailedAction()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var failedNow = SeedTicket(world);
        var recovered = SeedTicket(world);
        var tooOld = SeedTicket(world);
        var allGood = SeedTicket(world);
        var noRuns = SeedTicket(world);
        SeedRun(failedNow, Now.AddDays(-1), true, false);
        SeedRun(recovered, Now.AddDays(-3), false);
        SeedRun(recovered, Now.AddDays(-1), true);
        SeedRun(tooOld, Now.AddDays(-8), false);
        SeedRun(allGood, Now.AddHours(-2), true, true);

        Assert.True((await SignalsFor(failedNow)).AutomationFailed);
        Assert.False((await SignalsFor(recovered)).AutomationFailed);
        Assert.False((await SignalsFor(tooOld)).AutomationFailed);
        Assert.False((await SignalsFor(allGood)).AutomationFailed);
        Assert.False((await SignalsFor(noRuns)).AutomationFailed);
    }

    [Fact]
    public async Task AutomationFailed_ARunInsideTheWindowEdge_Counts()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        SeedRun(ticket, Now.AddDays(-7).AddMinutes(1), false);

        Assert.True((await SignalsFor(ticket)).AutomationFailed);
    }

    private Guid SeedRequiredField(Guid jobId, string name, bool required = true, bool confidential = false, bool? overrideRequired = null)
    {
        using var context = OpenTenantContext();
        var field = new TenantEntity.CustomField { Name = name, Type = CustomFieldTypeConstants.Text, IsRequired = required, IsConfidential = confidential };
        context.CustomField.Add(field);
        context.JobCustomField.Add(new TenantEntity.JobCustomField { JobId = jobId, CustomFieldId = field.Id, IsRequiredOverride = overrideRequired });
        context.SaveChanges();
        return field.Id;
    }

    private void SetFieldValue(Guid ticketId, Guid fieldId, string? value)
    {
        using var context = OpenTenantContext();
        var ticket = context.Ticket.Single(x => x.Id == ticketId);
        ticket.CustomFieldValues = new Dictionary<Guid, string?>(ticket.CustomFieldValues) { [fieldId] = value };
        context.SaveChanges();
    }

    [Fact]
    public async Task RequiredFieldsMissing_CountsRequiredFieldsWithoutAValue()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        var answered = SeedRequiredField(world.JobId, "License");
        var blank = SeedRequiredField(world.JobId, "Visa");
        var cleared = SeedRequiredField(world.JobId, "Notice");
        SeedRequiredField(world.JobId, "Missing entirely");
        SeedRequiredField(world.JobId, "Optional", required: false);
        SetFieldValue(ticket, answered, "RN-123");
        SetFieldValue(ticket, blank, "   ");
        SetFieldValue(ticket, cleared, null);

        Assert.Equal(3, (await SignalsFor(ticket)).RequiredFieldsMissingCount); // Visa (blank), Notice (cleared), Missing entirely
    }

    [Fact]
    public async Task RequiredFieldsMissing_IsZero_WhenEverythingRequiredIsAnswered_OrThereAreNoFields()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var complete = SeedTicket(world);
        var otherJob = SeedJob(world);
        var noFields = SeedTicket(world, jobId: otherJob);
        var field = SeedRequiredField(world.JobId, "License");
        SetFieldValue(complete, field, "RN-123");

        Assert.Equal(0, (await SignalsFor(complete)).RequiredFieldsMissingCount);
        Assert.Equal(0, (await SignalsFor(noFields)).RequiredFieldsMissingCount); // a field of ANOTHER job does not apply
    }

    [Fact]
    public async Task RequiredFieldsMissing_UsesThePerJobOverride()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        SeedRequiredField(world.JobId, "Relaxed here", required: true, overrideRequired: false);
        SeedRequiredField(world.JobId, "Strict here", required: false, overrideRequired: true);

        Assert.Equal(1, (await SignalsFor(ticket)).RequiredFieldsMissingCount);
    }

    [Fact]
    public async Task RequiredFieldsMissing_ConfidentialFieldsAreNotCountedWithoutViewConfidentialFields()
    {
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        SeedRequiredField(world.JobId, "Public", confidential: false);
        SeedRequiredField(world.JobId, "Secret", confidential: true);

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var without = await SignalsFor(ticket);
        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewConfidentialFields);
        var with = await SignalsFor(ticket);

        Assert.Equal(1, without.RequiredFieldsMissingCount);
        Assert.Equal(2, with.RequiredFieldsMissingCount);
    }

    // ---- whole-row sanity: a ticket with none of the signals

    [Fact]
    public async Task ATicketWithNothingGoingOn_HasOnlyTheStageTimeFields()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world, daysInStage: 1);

        var s = await SignalsFor(ticket);

        Assert.Equal(1, s.DaysInStage);
        Assert.Null(s.NextInterviewStart);
        Assert.Null(s.SlotOfferExpiresAt);
        Assert.Null(s.PendingCandidateAction);
        Assert.Null(s.OfferStatus);
        Assert.Null(s.OfferStartDate);
        Assert.Null(s.FeedbackExpected);
        Assert.Null(s.FeedbackSubmitted);
        Assert.False(s.FeedbackOverdue);
        Assert.Equal(0, s.FeedbackRemindersSent);
        Assert.Null(s.ScorecardYesCount);
        Assert.Null(s.ScorecardNoCount);
        Assert.Equal(0, s.UnreadMessageCount);
        Assert.Equal(0, s.NoteCount);
        Assert.Equal(0, s.OtherActiveApplicationCount);
        Assert.False(s.HasResume);
        Assert.False(s.IsReferral);
        Assert.Empty(s.Tags);
        Assert.False(s.HasLegalHold);
        Assert.False(s.AutomationFailed);
        Assert.Equal(0, s.RequiredFieldsMissingCount);
    }

    // ---- Chunk 67b: Do Not Return

    private Guid JobAtFacility(World world, Guid facilityId)
    {
        var jobId = SeedJob(world);
        using var context = OpenTenantContext();
        context.Job.Single(x => x.Id == jobId).FacilityId = facilityId;
        context.SaveChanges();
        return jobId;
    }

    [Fact]
    public async Task DoNotReturn_IsFilled_OnlyForATicketWhoseJobFacilityMatches_AndIsEmptyOtherwise()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (clientId, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        var (_, elsewhere) = SeedClientWithFacility("Sutter Health", "Sutter General");
        var atStMarys = SeedTicket(world, jobId: JobAtFacility(world, stMarys));
        var atElsewhere = SeedTicket(world, jobId: JobAtFacility(world, elsewhere));
        var noFacility = SeedTicket(world);
        SeedEvaluatedPlacement(world.CandidateId, stMarys);

        var matched = await SignalsFor(atStMarys);

        Assert.Equal(["Do Not Return at St. Mary's (facility), set 2026-09-12."], matched.DoNotReturn);
        Assert.Empty((await SignalsFor(atElsewhere)).DoNotReturn);
        Assert.Empty((await SignalsFor(noFacility)).DoNotReturn);
        Assert.NotEqual(Guid.Empty, clientId);
    }

    [Fact]
    public async Task DoNotReturn_AClientScope_MatchesASiblingFacility_ACleared_OneNothing_AndAClosedTicketIsLeftAlone()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (clientId, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        Guid north;
        using (var context = OpenTenantContext())
        {
            var facility = new TenantEntity.Facility { ClientId = clientId, Name = "Mercy North" };
            context.Facility.Add(facility);
            context.SaveChanges();
            north = facility.Id;
        }

        var atNorth = SeedTicket(world, jobId: JobAtFacility(world, north));
        var hiredAtNorth = SeedTicket(world, stageId: world.HiredStageId, jobId: JobAtFacility(world, north), candidateId: SeedCandidate("Other", "Person"));
        SeedEvaluatedPlacement(world.CandidateId, stMarys, cleared: true);
        Assert.Empty((await SignalsFor(atNorth)).DoNotReturn);

        SeedEvaluatedPlacement(world.CandidateId, stMarys, DoNotReturnScopeConstants.Client);
        var signal = await SignalsFor(atNorth);

        Assert.Equal(["Do Not Return at any Mercy Health facility (client), set 2026-09-12."], signal.DoNotReturn);
        Assert.Empty((await SignalsFor(hiredAtNorth)).DoNotReturn);
    }

    [Fact]
    public async Task DoNotReturn_ATicketThatIsNoLongerLive_CarriesNoWarning()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var (_, stMarys) = SeedClientWithFacility("Mercy Health", "St. Mary's");
        var hired = SeedTicket(world, stageId: world.HiredStageId, jobId: JobAtFacility(world, stMarys));
        var onHold = SeedTicket(world, stageId: world.OnHoldStageId, jobId: JobAtFacility(world, stMarys));
        SeedEvaluatedPlacement(world.CandidateId, stMarys);

        Assert.Empty((await SignalsFor(hired)).DoNotReturn);
        Assert.Single((await SignalsFor(onHold)).DoNotReturn);
    }
}
