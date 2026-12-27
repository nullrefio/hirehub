using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Interview.Models;
using Nullref.HireHub.Services.Core.Features.Interview.Services;
using Nullref.HireHub.Services.Core.Features.Message.Models;
using Nullref.HireHub.Services.Core.Features.Message.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Features.Notification.Utilities;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Email.Services;
using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Filtering;
using Nullref.HireHub.Services.Core.Tests.Features.Interview.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Notification.Services;

/// <summary>The trigger points of MOBILE-APP-PLAN.md sections 5.4 and 6.5, called directly and through the slices that raise them.
/// Recipients, generic copy (no candidate name), and "publishing never breaks the originating operation".</summary>
public class NotificationEventsTests : NotificationTestBase
{
    private sealed class ThrowingPublisher : INotificationPublisher
    {
        public Task Publish(IReadOnlyCollection<Guid> partyIds, NotificationTypeConstants type, NotificationPayload payload)
            => throw new InvalidOperationException("boom");
    }

    // ---------- TicketCreated (NewApplicant) ----------

    [Fact]
    public async Task TicketCreated_TellsTheJobsRecruiterActorsAndAssignee_NotTheActingUser_WithAGenericBody()
    {
        var recruiter = NewUser();
        var actor = NewUser();
        var assignee = NewUser();
        var seeded = SeedTicket(jobRecruiter: recruiter, assignedTo: assignee);
        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = seeded.JobId, JobRole = JobRoleConstants.Recruiter, UserId = actor });
            context.SaveChanges();
        }
        SignInAs(actor);

        await BuildEvents().TicketCreated(seeded.TicketId);

        var rows = Rows();
        Assert.Equal(2, rows.Count);
        Assert.Equal(new[] { StaffParty(recruiter), StaffParty(assignee) }.Order(), rows.Select(x => x.PartyId).Order());
        var row = rows[0];
        Assert.Equal(NotificationTypeConstants.NewApplicant, row.Type);
        Assert.Equal("New applicant", row.Title);
        Assert.Equal("ICU RN, Dallas: 1 new today", row.Body);
        Assert.Equal(NotificationRoutes.RecruiterJob(seeded.JobId), row.DataJson["route"]);
        Assert.Equal(seeded.TicketId.ToString(), row.DataJson["ticketId"]);
        AssertGeneric(row);
        Assert.Null(FindStaffParty(actor));
    }

    [Fact]
    public async Task TicketCreated_SkipsInactiveAccounts_AndAConfidentialJobsUnpermissionedOwner()
    {
        var inactive = NewUser();
        using (var context = OpenTenantContext())
        {
            context.UserAccount.Single(x => x.UserId == inactive).IsActive = false;
            context.SaveChanges();
        }
        var blind = NewUser();
        var sighted = NewUser(PermissionConstants.ViewConfidentialJobs);
        var open = SeedTicket(jobRecruiter: inactive);
        var secret = SeedTicket(jobRecruiter: blind, assignedTo: sighted, confidential: true);

        await BuildEvents().TicketCreated(open.TicketId);
        await BuildEvents().TicketCreated(secret.TicketId);

        var row = Assert.Single(Rows());
        Assert.Equal(StaffParty(sighted), row.PartyId);
        Assert.Null(FindStaffParty(inactive));
        Assert.Null(FindStaffParty(blind));
    }

    [Fact]
    public async Task TicketCreated_BodyIsTheJobTitleAndTheCountOfToday_NeverBelowOne()
    {
        var recruiter = NewUser();
        var first = SeedTicket(jobRecruiter: recruiter);

        await BuildEvents().TicketCreated(first.TicketId);

        Assert.Matches(@"^ICU RN, Dallas: [1-9]\d* new today$", Assert.Single(Rows()).Body);
    }

    [Fact]
    public async Task AnEventNeverThrows_WhenThePublisherFails_OrTheTicketIsUnknown()
    {
        var recruiter = NewUser();
        var seeded = SeedTicket(jobRecruiter: recruiter);
        var events = BuildEvents(new ThrowingPublisher());

        await events.TicketCreated(seeded.TicketId);
        await events.TicketCreated(Guid.NewGuid());
        await events.OfferNeedsApproval(Guid.NewGuid());
        await events.OfferExtended(Guid.NewGuid());
        await events.SlotOfferCreated(Guid.NewGuid());
        await events.CandidateActed(Guid.NewGuid(), CandidateActionKind.SlotSelected);
        await events.StageChanged(Guid.NewGuid(), null, Guid.NewGuid());
        await events.MessagePosted(Guid.NewGuid(), Guid.NewGuid());
        await events.FeedbackDue(recruiter, seeded.TicketId, Guid.NewGuid(), false);
        await events.StalledCandidates(recruiter, 2);

        Assert.Empty(Rows());
    }

    [Fact]
    public async Task ATicketCreatedThroughTheTicketService_RaisesNewApplicant_AndAFailingPublisherDoesNotBreakTheCreate()
    {
        var recruiter = NewUser();
        var seeded = SeedTicket(jobRecruiter: recruiter);

        TicketService Build(INotificationEvents events) => GetService<TicketService>(
            GetJobAuthorizationService(), GetService<AuditService>(), new TicketFilterEvaluator(), GetTicketEmailService(),
            GetTransitionRuleEvaluationService(), GetTransitionEffectExecutionService(), GetAutomationTriggerService(), null, events);

        var created = await Build(BuildEvents()).Create(new CreateTicketModel { Title = "x", CandidateId = seeded.CandidateId, JobId = seeded.JobId });
        var survived = await Build(BuildEvents(new ThrowingPublisher())).Create(new CreateTicketModel { Title = "y", CandidateId = seeded.CandidateId, JobId = seeded.JobId });

        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.NotEqual(Guid.Empty, survived.Id);
        var row = Assert.Single(Rows());
        Assert.Equal(NotificationTypeConstants.NewApplicant, row.Type);
        Assert.Equal(StaffParty(recruiter), row.PartyId);
    }

    // ---------- TicketsCreated (bulk NewApplicant) ----------

    private Guid AddTicketToJob(Seeded seeded, Guid? assignedTo = null)
    {
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate { FirstName = "Nia", LastName = "Nurse", Email = $"bulk-{Guid.NewGuid():N}@example.com" };
        context.Candidate.Add(candidate);
        var ticket = new TenantEntity.Ticket
        {
            Title = "t",
            CandidateId = candidate.Id,
            JobId = seeded.JobId,
            CurrentStageId = seeded.FirstStageId,
            CurrentStageEnteredAt = DateTime.UtcNow,
            AssignedToUserId = assignedTo,
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        return ticket.Id;
    }

    [Fact]
    public async Task TicketsCreated_OneJobWithThreeTickets_SendsOneNotificationToTheOwnersWithTheCounts()
    {
        var recruiter = NewUser();
        var seeded = SeedTicket(jobRecruiter: recruiter);
        var second = AddTicketToJob(seeded);
        var third = AddTicketToJob(seeded);

        await BuildEvents().TicketsCreated([seeded.TicketId, second, third]);

        var row = Assert.Single(Rows());
        Assert.Equal(StaffParty(recruiter), row.PartyId);
        Assert.Equal(NotificationTypeConstants.NewApplicant, row.Type);
        Assert.Equal("New applicants", row.Title);
        Assert.Equal("ICU RN, Dallas: 3 new today", row.Body);
        Assert.Equal(NotificationRoutes.RecruiterJob(seeded.JobId), row.DataJson["route"]);
        Assert.Equal(seeded.JobId.ToString(), row.DataJson["jobId"]);
        Assert.Equal(seeded.TicketId.ToString(), row.DataJson["ticketId"]);
        AssertGeneric(row);
    }

    [Fact]
    public async Task TicketsCreated_ASingleTicket_UsesTheSingularTitle()
    {
        var recruiter = NewUser();
        var seeded = SeedTicket(jobRecruiter: recruiter);

        await BuildEvents().TicketsCreated([seeded.TicketId]);

        var row = Assert.Single(Rows());
        Assert.Equal("New applicant", row.Title);
        Assert.Equal("ICU RN, Dallas: 1 new today", row.Body);
    }

    [Fact]
    public async Task TicketsCreated_TwoJobs_SendOneNotificationEach()
    {
        var recruiterA = NewUser();
        var recruiterB = NewUser();
        var a = SeedTicket(jobRecruiter: recruiterA, jobTitle: "Job A");
        var a2 = AddTicketToJob(a);
        var b = SeedTicket(jobRecruiter: recruiterB, jobTitle: "Job B");

        await BuildEvents().TicketsCreated([a.TicketId, b.TicketId, a2]);

        var rows = Rows();
        Assert.Equal(2, rows.Count);
        var rowA = Assert.Single(rows, x => x.PartyId == StaffParty(recruiterA));
        var rowB = Assert.Single(rows, x => x.PartyId == StaffParty(recruiterB));
        Assert.Equal("New applicants", rowA.Title);
        Assert.Equal("Job A: 2 new today", rowA.Body);
        Assert.Equal(NotificationRoutes.RecruiterJob(a.JobId), rowA.DataJson["route"]);
        Assert.Equal("New applicant", rowB.Title);
        Assert.Equal("Job B: 1 new today", rowB.Body);
        Assert.Equal(b.TicketId.ToString(), rowB.DataJson["ticketId"]);
    }

    [Fact]
    public async Task TicketsCreated_AnAssigneeIsToldOnceAboutTheJobWithTheirOwnTickets()
    {
        var recruiter = NewUser();
        var assignee = NewUser();
        var seeded = SeedTicket(jobRecruiter: recruiter);
        var second = AddTicketToJob(seeded, assignedTo: assignee);
        var third = AddTicketToJob(seeded);

        await BuildEvents().TicketsCreated([seeded.TicketId, second, third]);

        var rows = Rows();
        Assert.Equal(2, rows.Count);
        var owner = Assert.Single(rows, x => x.PartyId == StaffParty(recruiter));
        var assigned = Assert.Single(rows, x => x.PartyId == StaffParty(assignee));
        Assert.Equal("New applicants", owner.Title);
        Assert.Equal(seeded.TicketId.ToString(), owner.DataJson["ticketId"]);
        Assert.Equal("New applicant", assigned.Title);
        Assert.Equal(second.ToString(), assigned.DataJson["ticketId"]);
        Assert.Equal("ICU RN, Dallas: 3 new today", assigned.Body);
    }

    [Fact]
    public async Task TicketsCreated_ExcludesTheActingUser()
    {
        var recruiter = NewUser();
        var actor = NewUser();
        var seeded = SeedTicket(jobRecruiter: recruiter);
        var second = AddTicketToJob(seeded);
        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = seeded.JobId, JobRole = JobRoleConstants.Recruiter, UserId = actor });
            context.SaveChanges();
        }
        SignInAs(actor);

        await BuildEvents().TicketsCreated([seeded.TicketId, second]);

        var row = Assert.Single(Rows());
        Assert.Equal(StaffParty(recruiter), row.PartyId);
        Assert.Null(FindStaffParty(actor));
    }

    [Fact]
    public async Task TicketsCreated_EmptyInput_DoesNothing()
    {
        SeedTicket(jobRecruiter: NewUser());

        await BuildEvents().TicketsCreated([]);

        Assert.Empty(Rows());
    }

    [Fact]
    public async Task TicketsCreated_NeverThrows_WhenThePublisherFails_OrTheTicketsAreUnknown()
    {
        var seeded = SeedTicket(jobRecruiter: NewUser());

        await BuildEvents(new ThrowingPublisher()).TicketsCreated([seeded.TicketId]);
        await BuildEvents().TicketsCreated([Guid.NewGuid()]);

        Assert.Empty(Rows());
    }

    // ---------- StageChanged (StatusChanged) ----------

    private TicketService TicketServiceWithEvents()
        => GetService<TicketService>(
            GetJobAuthorizationService(), GetService<AuditService>(), new TicketFilterEvaluator(), GetTicketEmailService(),
            GetTransitionRuleEvaluationService(), GetTransitionEffectExecutionService(), GetAutomationTriggerService(), null, BuildEvents());

    private (Guid Second, Guid Third) SecondAndThirdStage(Guid pipelineIdOf, Action<TenantEntity.PipelineStage, TenantEntity.PipelineStage>? arrange = null)
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Job.Single(x => x.Id == pipelineIdOf).PipelineId;
        var stages = context.PipelineStage.Where(x => x.PipelineId == pipelineId).OrderBy(x => x.Ordinal).ToList();
        arrange?.Invoke(stages[1], stages[2]);
        context.SaveChanges();
        return (stages[1].Id, stages[2].Id);
    }

    [Fact]
    public async Task MovingATicket_ToAStageWithADifferentCandidateFacingName_NotifiesTheCandidate_WithAGenericBody()
    {
        AllowAnyMove();
        var seeded = SeedTicket();
        var (second, _) = SecondAndThirdStage(seeded.JobId);

        await TicketServiceWithEvents().MoveStage(seeded.TicketId, new MoveTicketStageModel { StageId = second });

        var row = Assert.Single(Rows());
        Assert.Equal(NotificationTypeConstants.StatusChanged, row.Type);
        Assert.Equal(CandidateParty(CandidateEmail), row.PartyId);
        Assert.Equal(NotificationRoutes.CandidateApplication(seeded.TicketId), row.DataJson["route"]);
        AssertGeneric(row);
        Assert.DoesNotContain("Screen", row.Body);
    }

    [Fact]
    public async Task MovingATicket_BetweenStagesWithTheSameCandidateFacingName_StaysSilent()
    {
        AllowAnyMove();
        var seeded = SeedTicket();
        using (var context = OpenTenantContext())
        {
            var pipelineId = context.Job.Single(x => x.Id == seeded.JobId).PipelineId;
            foreach (var stage in context.PipelineStage.Where(x => x.PipelineId == pipelineId))
                stage.CandidateFacingName = "In review";
            context.SaveChanges();
        }
        var (second, third) = SecondAndThirdStage(seeded.JobId);

        await TicketServiceWithEvents().MoveStage(seeded.TicketId, new MoveTicketStageModel { StageId = second });
        await TicketServiceWithEvents().MoveStage(seeded.TicketId, new MoveTicketStageModel { StageId = third });

        Assert.Empty(Rows());
    }

    [Fact]
    public async Task MovingATicket_ForACandidateWithoutAnEmail_NotifiesNobody()
    {
        AllowAnyMove();
        var seeded = SeedTicket(candidateEmail: null);
        var (second, _) = SecondAndThirdStage(seeded.JobId);

        await TicketServiceWithEvents().MoveStage(seeded.TicketId, new MoveTicketStageModel { StageId = second });

        Assert.Empty(Rows());
    }

    // ---------- messages, both directions ----------

    private (MessageService Staff, CandidateMessageService Candidate) MessageServices()
    {
        var events = BuildEvents();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["PublicSiteBaseUrl"] = "https://careers.example.com" }).Build();
        var staff = GetService<MessageService>(GetJobAuthorizationService(), OpenAdminContext(), new FakeEmailSender(), config, events);
        var candidate = GetService<CandidateMessageService>(
            new CandidateContextService { Email = CandidateEmail, TenantId = TenantId, Slug = Slug }, events);
        return (staff, candidate);
    }

    [Fact]
    public async Task AStaffMessage_NotifiesTheCandidate_AndTheCandidatesReply_NotifiesTheRecruiter()
    {
        var recruiter = NewUser(PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates);
        SignInAs(recruiter);
        var seeded = SeedTicket(jobRecruiter: recruiter);
        var (staff, candidate) = MessageServices();

        var conversation = await staff.CreateConversation(new CreateConversationModel { TicketId = seeded.TicketId, Body = "Hello Nia, can we talk about your nursing license?" });

        var toCandidate = Assert.Single(Rows());
        Assert.Equal(NotificationTypeConstants.NewMessage, toCandidate.Type);
        Assert.Equal(CandidateParty(CandidateEmail), toCandidate.PartyId);
        Assert.Equal(NotificationRoutes.CandidateConversation(conversation.ConversationId), toCandidate.DataJson["route"]);
        Assert.DoesNotContain("license", toCandidate.Body);
        AssertGeneric(toCandidate);

        await candidate.PostMessage(conversation.ConversationId, new CreateMessageModel { Body = "Sure, call me." });

        var toRecruiter = Rows().Single(x => x.Type == NotificationTypeConstants.CandidateMessage);
        Assert.Equal(StaffParty(recruiter), toRecruiter.PartyId);
        Assert.Equal(NotificationRoutes.RecruiterConversation(conversation.ConversationId), toRecruiter.DataJson["route"]);
        Assert.DoesNotContain("call me", toRecruiter.Body);

        await staff.PostMessage(conversation.ConversationId, new CreateMessageModel { Body = "Great." });
        Assert.Equal(2, Rows().Count(x => x.Type == NotificationTypeConstants.NewMessage));
    }

    [Fact]
    public async Task ACandidateStartingAConversation_NotifiesTheRecruiter()
    {
        var recruiter = NewUser();
        var seeded = SeedTicket(jobRecruiter: recruiter);
        var (_, candidate) = MessageServices();

        await candidate.CreateConversation(new CreateConversationModel { TicketId = seeded.TicketId, Body = "Hi" });

        var row = Assert.Single(Rows());
        Assert.Equal(NotificationTypeConstants.CandidateMessage, row.Type);
        Assert.Equal(StaffParty(recruiter), row.PartyId);
    }

    [Fact]
    public async Task AnArchivedConversation_IsMuted()
    {
        var recruiter = NewUser(PermissionConstants.ViewCandidates, PermissionConstants.EditCandidates);
        SignInAs(recruiter);
        var seeded = SeedTicket(jobRecruiter: recruiter);
        var (staff, candidate) = MessageServices();
        var conversation = await staff.CreateConversation(new CreateConversationModel { TicketId = seeded.TicketId, Body = "Hello" });
        await candidate.Archive(conversation.ConversationId, true);
        var before = Rows().Count;

        await staff.PostMessage(conversation.ConversationId, new CreateMessageModel { Body = "Again" });

        Assert.Equal(before, Rows().Count);
    }

    // ---------- offers ----------

    private OfferService OfferServiceWithEvents()
        => GetService<OfferService>(GetJobAuthorizationService(), GetService<AuditService>(), new OfferLetterRenderingService(), null, null, BuildEvents());

    private Guid SeedOffer(Guid ticketId, OfferStatusConstants status, string? token = null, Guid? templateId = null)
    {
        using var context = OpenTenantContext();
        var offer = new TenantEntity.Offer
        {
            TicketId = ticketId, Status = status, CompensationAmount = 100000m, CompensationCurrency = "USD", StartDate = DateTime.UtcNow.AddDays(30),
            Token = token, OfferLetterTemplateId = templateId,
        };
        context.Offer.Add(offer);
        context.SaveChanges();
        return offer.Id;
    }

    [Fact]
    public async Task SubmittingAnOffer_NotifiesTheApprovers_ButNotTheSubmitterNorAScorecardAuthor_AndNeverTheCompensation()
    {
        var submitter = NewUser(PermissionConstants.ApproveOffer);
        var approver = NewUser(PermissionConstants.ApproveOffer);
        var author = NewUser(PermissionConstants.ApproveOffer);
        var noRight = NewUser(PermissionConstants.ViewCandidates);
        var seeded = SeedTicket();
        SeedScorecardBy(author, seeded.TicketId);
        var offerId = SeedOffer(seeded.TicketId, OfferStatusConstants.Draft);
        SignInAs(submitter);

        await OfferServiceWithEvents().SubmitForApproval(seeded.TicketId, new SubmitForApprovalOfferModel { OfferId = offerId });

        var row = Assert.Single(Rows());
        Assert.Equal(NotificationTypeConstants.ApprovalNeeded, row.Type);
        Assert.Equal(StaffParty(approver), row.PartyId);
        Assert.Equal(NotificationRoutes.RecruiterApprovals, row.DataJson["route"]);
        Assert.Equal(offerId.ToString(), row.DataJson["offerId"]);
        Assert.DoesNotContain("100000", row.Title + row.Body);
        AssertGeneric(row);
        Assert.Null(FindStaffParty(noRight));
    }

    private void SeedScorecardBy(Guid userId, Guid ticketId)
    {
        using var context = OpenTenantContext();
        var panel = new TenantEntity.InterviewPanel { TicketId = ticketId, ScheduledStart = DateTime.UtcNow, ScheduledEnd = DateTime.UtcNow.AddHours(1), Status = InterviewPanelStatusConstants.Scheduled };
        context.InterviewPanel.Add(panel);
        var kit = new TenantEntity.InterviewKit { InterviewPanelId = panel.Id };
        context.InterviewKit.Add(kit);
        context.ScorecardSubmission.Add(new TenantEntity.ScorecardSubmission { InterviewKitId = kit.Id, InterviewerUserId = userId, Status = ScorecardSubmissionStatusConstants.Submitted });
        context.SaveChanges();
    }

    [Fact]
    public async Task AJobWithDesignatedApprovers_RoutesTheApprovalOnlyToThem()
    {
        var submitter = NewUser(PermissionConstants.ApproveOffer);
        var designated = NewUser(PermissionConstants.ApproveOffer);
        NewUser(PermissionConstants.ApproveOffer);
        var seeded = SeedTicket();
        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = seeded.JobId, JobRole = JobRoleConstants.Approver, UserId = designated });
            context.SaveChanges();
        }
        var offerId = SeedOffer(seeded.TicketId, OfferStatusConstants.Draft);
        SignInAs(submitter);

        await OfferServiceWithEvents().SubmitForApproval(seeded.TicketId, new SubmitForApprovalOfferModel { OfferId = offerId });

        Assert.Equal(StaffParty(designated), Assert.Single(Rows()).PartyId);
    }

    [Fact]
    public async Task ExtendingAnOffer_NotifiesTheCandidate()
    {
        var seeded = SeedTicket();
        Guid templateId;
        using (var context = OpenTenantContext())
        {
            var template = new TenantEntity.OfferLetterTemplate { Name = "t", Subject = "Your offer", Body = "Dear {{candidate.first_name}}", Version = 1 };
            context.OfferLetterTemplate.Add(template);
            context.Company.Add(new TenantEntity.Company { Name = "Acme Co" });
            context.SaveChanges();
            templateId = template.Id;
        }
        var offerId = SeedOffer(seeded.TicketId, OfferStatusConstants.Approved, templateId: templateId);
        SignInAsAdmin();

        await OfferServiceWithEvents().Extend(seeded.TicketId, new ExtendOfferModel { OfferId = offerId });

        var row = Assert.Single(Rows());
        Assert.Equal(NotificationTypeConstants.OfferReceived, row.Type);
        Assert.Equal(CandidateParty(CandidateEmail), row.PartyId);
        Assert.Equal(NotificationRoutes.CandidateOffer(offerId), row.DataJson["route"]);
        AssertGeneric(row);
    }

    [Fact]
    public async Task TheCandidateAcceptingOrDecliningAnOffer_NotifiesTheJobsRecruiter()
    {
        var recruiter = NewUser();
        var accepted = SeedTicket(jobRecruiter: recruiter);
        var declined = SeedTicket(jobRecruiter: recruiter);
        SeedOffer(accepted.TicketId, OfferStatusConstants.Extended, token: "accept-token");
        SeedOffer(declined.TicketId, OfferStatusConstants.Extended, token: "decline-token");
        var service = OfferServiceWithEvents();

        await service.Accept("accept-token", new AcceptOfferModel { SignedByName = "Nia Nurse" });
        await service.Decline("decline-token", new DeclineOfferModel());

        var rows = Rows();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, x =>
        {
            Assert.Equal(NotificationTypeConstants.CandidateActionDone, x.Type);
            Assert.Equal(StaffParty(recruiter), x.PartyId);
            AssertGeneric(x);
        });
        Assert.Equal("OfferAccepted", rows[0].DataJson["action"]);
        Assert.Equal("OfferDeclined", rows[1].DataJson["action"]);
    }

    // ---------- interviews ----------

    [Fact]
    public async Task CreatingASlotOffer_InvitesTheCandidate()
    {
        var seeded = SeedTicket();
        SignInAsAdmin();
        var scheduling = GetService<InterviewSchedulingService>(GetJobAuthorizationService(), GetService<AuditService>(), new FakeCalendarSyncService());
        var service = GetService<InterviewSlotOfferService>(GetJobAuthorizationService(), scheduling, BuildEvents());
        var start = DateTime.UtcNow.AddDays(2);
        var interviewer = NewUser();
        using (var context = OpenTenantContext())
        {
            context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = seeded.JobId, JobRole = JobRoleConstants.Interviewer, UserId = interviewer });
            context.SaveChanges();
        }

        var offer = await service.Create(seeded.TicketId, new SaveInterviewSlotOfferModel
        {
            ExpiresAt = DateTime.UtcNow.AddDays(5),
            ParticipantUserIds = [interviewer],
            Options = [new InterviewSlotOptionInputModel { Start = start, End = start.AddMinutes(30) }],
        });

        var row = Assert.Single(Rows());
        Assert.Equal(NotificationTypeConstants.InterviewInvite, row.Type);
        Assert.Equal(CandidateParty(CandidateEmail), row.PartyId);
        Assert.Equal(NotificationRoutes.CandidateSlotOffer(offer.Id), row.DataJson["route"]);
        AssertGeneric(row);
    }

    [Fact]
    public async Task ACandidateWhoPicksASlot_NotifiesTheJobsRecruiter()
    {
        var recruiter = NewUser();
        var seeded = SeedTicket(jobRecruiter: recruiter);

        await BuildEvents().CandidateActed(seeded.TicketId, CandidateActionKind.SlotSelected);

        var row = Assert.Single(Rows());
        Assert.Equal(NotificationTypeConstants.CandidateActionDone, row.Type);
        Assert.Equal(StaffParty(recruiter), row.PartyId);
        Assert.Equal(NotificationRoutes.RecruiterCandidate(seeded.CandidateId), row.DataJson["route"]);
        Assert.Equal("SlotSelected", row.DataJson["action"]);
    }

    // ---------- feedback and SLA ----------

    [Fact]
    public async Task FeedbackDue_NotifiesTheInterviewer_AndTheFinalReminderSaysSo()
    {
        var interviewer = NewUser();
        var ticketId = Guid.NewGuid();
        var panelId = Guid.NewGuid();

        await BuildEvents().FeedbackDue(interviewer, ticketId, panelId, isFinalReminder: false);
        await BuildEvents().FeedbackDue(interviewer, ticketId, panelId, isFinalReminder: true);

        var rows = Rows();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, x =>
        {
            Assert.Equal(NotificationTypeConstants.ScorecardDue, x.Type);
            Assert.Equal(StaffParty(interviewer), x.PartyId);
            Assert.Equal(panelId.ToString(), x.DataJson["interviewPanelId"]);
            Assert.Equal(NotificationRoutes.RecruiterScorecard(panelId), x.DataJson["route"]);
        });
        Assert.StartsWith("Final reminder", rows[1].Title);
    }

    [Fact]
    public async Task StalledCandidates_NotifiesTheRecruiter_WithTheCountOnly()
    {
        var recruiter = NewUser();

        await BuildEvents().StalledCandidates(recruiter, 1);
        await BuildEvents().StalledCandidates(recruiter, 4);

        var rows = Rows();
        Assert.All(rows, x => Assert.Equal(NotificationTypeConstants.StageStalled, x.Type));
        Assert.Equal("1 candidate is past the target time in their stage.", rows[0].Body);
        Assert.Equal("4 candidates are past the target time in their stage.", rows[1].Body);
    }
}
