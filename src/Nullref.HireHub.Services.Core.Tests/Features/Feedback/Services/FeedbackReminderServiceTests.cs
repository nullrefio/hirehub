using Microsoft.Extensions.Configuration;
using Nullref.HireHub.Services.Core.Features.Chat.Services;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Feedback.Services;
using Nullref.HireHub.Services.Core.Features.Feedback.Utilities;
using Nullref.HireHub.Services.Core.Tests.Features.Chat;
using Nullref.HireHub.Services.Core.Tests.Features.Email.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Feedback.Services;

/// <summary>
/// Chunk 50a -- FeedbackReminderService.SendReminders. The clock is passed in, so every timing test names its own "now". One
/// interview ends at <see cref="End"/>; with the default 24 hours, reminder 1 is due at End + 24h and reminder 2 at End + 72h.
/// </summary>
public class FeedbackReminderServiceTests : TestBase
{
    private static readonly DateTime End = new(2026, 9, 20, 15, 0, 0, DateTimeKind.Utc);

    private readonly FakeEmailSender _sender = new();

    private sealed class FailingOnceSender : IEmailSender
    {
        public int Attempts { get; private set; }
        public List<string> Sent { get; } = [];

        public Task Send(string toEmail, string subject, string body)
        {
            Attempts++;
            if (Attempts == 1) throw new InvalidOperationException("SMTP down");
            Sent.Add(toEmail);
            return Task.CompletedTask;
        }
    }

    private FeedbackReminderService Build(IEmailSender? sender = null, string? appBaseUrl = "https://app.example.com")
    {
        var values = new Dictionary<string, string?>();
        if (appBaseUrl != null) values["AppBaseUrl"] = appBaseUrl;
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        return GetService<FeedbackReminderService>(GetJobAuthorizationService(), sender ?? _sender, config);
    }

    private record Fixture(Guid JobId, Guid TicketId, Guid PanelId, Guid KitId, Guid InterviewerId, Guid StageId);

    private void SeedCompany(bool enabled = true, int hours = 24)
    {
        using var context = OpenTenantContext();
        context.Company.Add(new TenantEntity.Company { Name = "Acme", FeedbackRemindersEnabled = enabled, FeedbackReminderAfterHours = hours });
        context.SaveChanges();
    }

    private Guid SeedUser(string first, string last, bool active = true, string? email = null)
    {
        using var context = OpenTenantContext();
        var user = new TenantEntity.UserAccount { FirstName = first, LastName = last, Email = email ?? $"{first}.{last}@acme.test".ToLowerInvariant(), IsActive = active };
        context.UserAccount.Add(user);
        context.SaveChanges();
        return user.UserId;
    }

    private Fixture SeedInterview(
        StageKindConstants stageKind = StageKindConstants.Active,
        InterviewPanelStatusConstants status = InterviewPanelStatusConstants.Scheduled,
        bool withKit = true,
        bool ticketDeleted = false,
        bool confidential = false,
        Guid? interviewerId = null)
    {
        interviewerId ??= SeedUser("Ivy", "Interviewer");
        using var context = OpenTenantContext();

        var pipeline = new TenantEntity.Pipeline { Name = $"pipeline-{Guid.NewGuid():N}" };
        context.Pipeline.Add(pipeline);
        var stage = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Onsite", Ordinal = 0, Kind = stageKind, Milestone = StageMilestoneConstants.Applied };
        context.PipelineStage.Add(stage);
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipeline.Id, IsConfidential = confidential };
        context.Job.Add(job);
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        context.Candidate.Add(candidate);
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"), Title = "t", CandidateId = candidate.Id, JobId = job.Id,
            CurrentStageId = stage.Id, CurrentStageEnteredAt = End, IsDeleted = ticketDeleted,
        };
        context.Ticket.Add(ticket);
        var panel = new TenantEntity.InterviewPanel { TicketId = ticket.Id, Status = status, ScheduledStart = End.AddHours(-1), ScheduledEnd = End };
        context.InterviewPanel.Add(panel);
        context.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = panel.Id, UserId = interviewerId.Value });
        var kit = new TenantEntity.InterviewKit { InterviewPanelId = panel.Id };
        if (withKit) context.InterviewKit.Add(kit);
        context.SaveChanges();
        return new Fixture(job.Id, ticket.Id, panel.Id, kit.Id, interviewerId.Value, stage.Id);
    }

    private void SeedRecruiter(Guid jobId, Guid userId)
    {
        using var context = OpenTenantContext();
        context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, UserId = userId, JobRole = JobRoleConstants.Recruiter });
        context.SaveChanges();
    }

    private void SeedScorecard(Fixture f, ScorecardSubmissionStatusConstants status, Guid? userId = null)
    {
        using var context = OpenTenantContext();
        context.ScorecardSubmission.Add(new TenantEntity.ScorecardSubmission { InterviewKitId = f.KitId, InterviewerUserId = userId ?? f.InterviewerId, Status = status });
        context.SaveChanges();
    }

    private List<(Guid UserId, int Number)> Recorded(Guid panelId)
    {
        using var context = OpenTenantContext();
        return context.FeedbackReminder.Where(x => x.InterviewPanelId == panelId).AsEnumerable().Select(x => (x.UserId, x.ReminderNumber)).ToList();
    }

    // ---- timing ----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task NotYetDue_SendsNothing()
    {
        SeedCompany();
        var f = SeedInterview();

        var sent = await Build().SendReminders(End.AddHours(23).AddMinutes(59));

        Assert.Equal(0, sent);
        Assert.Empty(_sender.Sent);
        Assert.Empty(Recorded(f.PanelId));
    }

    [Fact]
    public async Task ExactlyAtTheFirstDueTime_SendsReminderOneWithCandidateJobAndDeepLink()
    {
        SeedCompany();
        var f = SeedInterview();

        var sent = await Build().SendReminders(End.AddHours(24));

        Assert.Equal(1, sent);
        var mail = Assert.Single(_sender.Sent);
        Assert.Equal("ivy.interviewer@acme.test", mail.ToEmail);
        Assert.Contains("Ada Lovelace", mail.Subject);
        Assert.Contains("Staff Engineer", mail.Subject);
        Assert.Contains($"https://app.example.com/tickets/{f.TicketId}/interview-panels/{f.PanelId}/kit/submission", mail.Body);
        Assert.DoesNotContain("final reminder", mail.Body, StringComparison.OrdinalIgnoreCase);
        Assert.Equal([(f.InterviewerId, 1)], Recorded(f.PanelId));
    }

    [Fact]
    public async Task RunningTwiceAtTheSameTime_DoesNotSendAReminderTwice()
    {
        SeedCompany();
        var f = SeedInterview();
        var service = Build();

        var first = await service.SendReminders(End.AddHours(30));
        var second = await service.SendReminders(End.AddHours(30));

        Assert.Equal(1, first);
        Assert.Equal(0, second);
        Assert.Single(_sender.Sent);
        Assert.Single(Recorded(f.PanelId));
    }

    [Fact]
    public async Task RunningManyTimesBetweenTheTwoDueTimes_StillSendsOnlyReminderOne()
    {
        SeedCompany();
        var f = SeedInterview();
        var service = Build();

        for (var hours = 25; hours < 72; hours += 3)
            await service.SendReminders(End.AddHours(hours));

        Assert.Single(_sender.Sent);
        Assert.Equal([(f.InterviewerId, 1)], Recorded(f.PanelId));
    }

    [Fact]
    public async Task AtThreeTimesTheDelay_SendsTheFinalReminderAndNeverAThird()
    {
        SeedCompany();
        var f = SeedInterview();
        var service = Build();

        await service.SendReminders(End.AddHours(24));
        await service.SendReminders(End.AddHours(72));
        for (var hours = 73; hours < 72 + 40; hours += 4)
            await service.SendReminders(End.AddHours(hours));

        Assert.Equal(2, _sender.Sent.Count);
        Assert.Contains("final reminder", _sender.Sent[1].Body, StringComparison.OrdinalIgnoreCase);
        Assert.Equal([(f.InterviewerId, 1), (f.InterviewerId, 2)], Recorded(f.PanelId).OrderBy(x => x.Number).ToList());
    }

    [Fact]
    public async Task WorkerDownPastTheFinalDueTime_SendsOnlyTheFinalReminder()
    {
        SeedCompany();
        var f = SeedInterview();

        await Build().SendReminders(End.AddHours(80));

        var mail = Assert.Single(_sender.Sent);
        Assert.Contains("Final reminder", mail.Subject);
        Assert.Equal([(f.InterviewerId, 2)], Recorded(f.PanelId));
    }

    [Fact]
    public async Task InterviewLongPastTheCatchUpWindow_IsIgnored()
    {
        SeedCompany();
        var f = SeedInterview();

        var sent = await Build().SendReminders(End.AddHours(72).Add(FeedbackReminderRules.CatchUpWindow).AddMinutes(1));

        Assert.Equal(0, sent);
        Assert.Empty(Recorded(f.PanelId));
    }

    [Fact]
    public async Task CompanyDelayIsRespected()
    {
        SeedCompany(hours: 6);
        var f = SeedInterview();
        var service = Build();

        Assert.Equal(0, await service.SendReminders(End.AddHours(5)));
        Assert.Equal(1, await service.SendReminders(End.AddHours(6)));
        Assert.Equal(1, await service.SendReminders(End.AddHours(18)));

        Assert.Equal([1, 2], Recorded(f.PanelId).Select(x => x.Number).Order().ToList());
    }

    // ---- company settings --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task RemindersDisabled_SendsNothing()
    {
        SeedCompany(enabled: false);
        var f = SeedInterview();

        var sent = await Build().SendReminders(End.AddHours(100));

        Assert.Equal(0, sent);
        Assert.Empty(_sender.Sent);
        Assert.Empty(Recorded(f.PanelId));
    }

    [Fact]
    public async Task NoCompanyRow_SendsNothing()
    {
        SeedInterview();

        Assert.Equal(0, await Build().SendReminders(End.AddHours(30)));
    }

    [Fact]
    public async Task ReEnabling_ResumesWithoutRepeatingWhatWasSent()
    {
        SeedCompany();
        var f = SeedInterview();
        var service = Build();
        await service.SendReminders(End.AddHours(25));

        var company = await Ctx.Company.SingleAsync();
        company.FeedbackRemindersEnabled = false;
        await Ctx.SaveChangesAsync();
        Assert.Equal(0, await service.SendReminders(End.AddHours(30)));

        company.FeedbackRemindersEnabled = true;
        await Ctx.SaveChangesAsync();
        Assert.Equal(0, await service.SendReminders(End.AddHours(31)));

        Assert.Single(_sender.Sent);
    }

    private TenantDataContextType Ctx => serviceConfiguration.TenantContext;

    // ---- who is (not) reminded ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task AlreadySubmitted_IsNotReminded_ButADraftIs()
    {
        SeedCompany();
        var submitter = SeedUser("Sam", "Submitter");
        var f = SeedInterview(interviewerId: SeedUser("Dana", "Draft"));
        using (var context = OpenTenantContext())
        {
            context.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = f.PanelId, UserId = submitter });
            context.SaveChanges();
        }
        SeedScorecard(f, ScorecardSubmissionStatusConstants.Submitted, submitter);
        SeedScorecard(f, ScorecardSubmissionStatusConstants.Draft);

        var sent = await Build().SendReminders(End.AddHours(25));

        Assert.Equal(1, sent);
        Assert.Equal("dana.draft@acme.test", Assert.Single(_sender.Sent).ToEmail);
    }

    [Fact]
    public async Task CancelledPanel_IsSkipped()
    {
        SeedCompany();
        SeedInterview(status: InterviewPanelStatusConstants.Cancelled);

        Assert.Equal(0, await Build().SendReminders(End.AddHours(25)));
    }

    [Fact]
    public async Task PanelWithoutAKit_IsSkipped_BecauseThereIsNothingToSubmit()
    {
        SeedCompany();
        SeedInterview(withKit: false);

        Assert.Equal(0, await Build().SendReminders(End.AddHours(25)));
    }

    [Theory]
    [InlineData(StageKindConstants.Hired)]
    [InlineData(StageKindConstants.Rejected)]
    [InlineData(StageKindConstants.Withdrawn)]
    public async Task ClosedTicket_IsSkipped(StageKindConstants kind)
    {
        SeedCompany();
        SeedInterview(stageKind: kind);

        Assert.Equal(0, await Build().SendReminders(End.AddHours(25)));
    }

    [Fact]
    public async Task OnHoldTicket_IsStillReminded()
    {
        SeedCompany();
        SeedInterview(stageKind: StageKindConstants.OnHold);

        Assert.Equal(1, await Build().SendReminders(End.AddHours(25)));
    }

    [Fact]
    public async Task DeletedTicket_IsSkipped()
    {
        SeedCompany();
        SeedInterview(ticketDeleted: true);

        Assert.Equal(0, await Build().SendReminders(End.AddHours(25)));
    }

    [Fact]
    public async Task InactiveInterviewer_IsSkipped()
    {
        SeedCompany();
        SeedInterview(interviewerId: SeedUser("Gone", "Person", active: false));

        Assert.Equal(0, await Build().SendReminders(End.AddHours(25)));
    }

    // ---- the recruiter copy ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ReminderOne_IsNotCopiedToTheRecruiter()
    {
        SeedCompany();
        var f = SeedInterview();
        SeedRecruiter(f.JobId, SeedUser("Rita", "Recruiter"));

        await Build().SendReminders(End.AddHours(25));

        Assert.Equal(["ivy.interviewer@acme.test"], _sender.Sent.Select(x => x.ToEmail).ToList());
    }

    [Fact]
    public async Task ReminderTwo_IsCopiedToTheJobsActiveRecruiters_ExceptTheInterviewerThemselves()
    {
        SeedCompany();
        var f = SeedInterview();
        SeedRecruiter(f.JobId, SeedUser("Rita", "Recruiter"));
        SeedRecruiter(f.JobId, SeedUser("Old", "Recruiter", active: false));
        SeedRecruiter(f.JobId, f.InterviewerId);
        var otherJob = SeedInterview(status: InterviewPanelStatusConstants.Cancelled);
        SeedRecruiter(otherJob.JobId, SeedUser("Other", "Recruiter"));

        var sent = await Build().SendReminders(End.AddHours(73));

        Assert.Equal(1, sent);
        Assert.Equal(2, _sender.Sent.Count);
        var recipients = _sender.Sent.Select(x => x.ToEmail).ToList();
        Assert.Contains("rita.recruiter@acme.test", recipients);
        Assert.DoesNotContain("old.recruiter@acme.test", recipients);
        Assert.DoesNotContain("other.recruiter@acme.test", recipients);
        Assert.Equal(1, recipients.Count(x => x == "ivy.interviewer@acme.test"));
        var copy = _sender.Sent.Single(x => x.ToEmail == "rita.recruiter@acme.test");
        Assert.Contains("Ivy Interviewer", copy.Body);
        Assert.Contains("Ada Lovelace", copy.Body);
    }

    [Fact]
    public async Task ReminderTwoCopy_IsNotSentAgainOnALaterRun()
    {
        SeedCompany();
        var f = SeedInterview();
        SeedRecruiter(f.JobId, SeedUser("Rita", "Recruiter"));
        var service = Build();

        await service.SendReminders(End.AddHours(73));
        await service.SendReminders(End.AddHours(74));

        Assert.Equal(2, _sender.Sent.Count);
    }

    // ---- degradation and failure -------------------------------------------------------------------------------------------

    [Fact]
    public async Task WithoutABaseUrl_TheReminderStillGoesOut_WithoutALink()
    {
        SeedCompany();
        SeedInterview();

        await Build(appBaseUrl: null).SendReminders(End.AddHours(25));

        var mail = Assert.Single(_sender.Sent);
        Assert.DoesNotContain("http", mail.Body);
    }

    [Fact]
    public async Task AFailedSend_IsRetriedOnTheNextRun_AndNeverSentTwice()
    {
        SeedCompany();
        var f = SeedInterview();
        var sender = new FailingOnceSender();
        var service = Build(sender);

        Assert.Equal(0, await service.SendReminders(End.AddHours(25)));
        Assert.Empty(Recorded(f.PanelId));

        Assert.Equal(1, await service.SendReminders(End.AddHours(26)));
        Assert.Equal(0, await service.SendReminders(End.AddHours(27)));

        Assert.Single(sender.Sent);
        Assert.Single(Recorded(f.PanelId));
    }

    [Fact]
    public void DueNumber_IsNullBeforeN_OneFromN_TwoFromThreeN()
    {
        Assert.Null(FeedbackReminderRules.DueNumber(End, 24, End.AddHours(24).AddTicks(-1)));
        Assert.Equal(1, FeedbackReminderRules.DueNumber(End, 24, End.AddHours(24)));
        Assert.Equal(1, FeedbackReminderRules.DueNumber(End, 24, End.AddHours(72).AddTicks(-1)));
        Assert.Equal(2, FeedbackReminderRules.DueNumber(End, 24, End.AddHours(72)));
        Assert.Equal(2, FeedbackReminderRules.DueNumber(End, 24, End.AddHours(500)));
    }

    // ---- Chunk 50b: FeedbackOverdue chat event ------------------------------------------------------------------------------

    private FeedbackReminderService BuildWithChat(RecordingChatNotifier chat, IEmailSender? sender = null)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["AppBaseUrl"] = "https://app.example.com" }).Build();
        return GetService<FeedbackReminderService>(GetJobAuthorizationService(), sender ?? _sender, config, chat);
    }

    [Fact]
    public async Task ARecordedReminder_AlsoWritesAScorecardDueNotificationForTheInterviewer()
    {
        SeedCompany();
        var f = SeedInterview();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["AppBaseUrl"] = "https://app.example.com" }).Build();
        var events = GetService<Nullref.HireHub.Services.Core.Features.Notification.Services.NotificationEvents>(
            GetService<Nullref.HireHub.Services.Core.Features.Notification.Services.NotificationPublisher>(OpenAdminContext()), GetJobAuthorizationService());
        var service = GetService<FeedbackReminderService>(GetJobAuthorizationService(), _sender, config, null, events);

        await service.SendReminders(End.AddHours(24));

        using var context = OpenTenantContext();
        var row = Assert.Single(context.Notification);
        Assert.Equal(NotificationTypeConstants.ScorecardDue, row.Type);
        Assert.Equal(context.Party.Single(x => x.StaffUserId == f.InterviewerId).Id, row.PartyId);
        Assert.Equal(f.PanelId.ToString(), row.DataJson["interviewPanelId"]);
    }

    [Fact]
    public async Task ARecordedReminder_PublishesOneFeedbackOverdueEventForTheTicket()
    {
        SeedCompany();
        var f = SeedInterview();
        var chat = new RecordingChatNotifier();

        await BuildWithChat(chat).SendReminders(End.AddHours(24));

        var published = Assert.Single(chat.Events);
        Assert.Equal(new ChatEvent(ChatEventKindConstants.FeedbackOverdue, f.TicketId, 1, 1), published);
    }

    [Fact]
    public async Task TwoInterviewersOnOnePanel_ShareOneEvent_WithTheCount()
    {
        SeedCompany();
        var f = SeedInterview();
        var second = SeedUser("Sam", "Second");
        using (var context = OpenTenantContext())
        {
            context.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = f.PanelId, UserId = second });
            context.SaveChanges();
        }
        var chat = new RecordingChatNotifier();

        await BuildWithChat(chat).SendReminders(End.AddHours(24));
        await BuildWithChat(chat).SendReminders(End.AddHours(30));

        var published = Assert.Single(chat.Events);
        Assert.Equal(2, published.PendingCount);
        Assert.Equal(1, published.ReminderNumber);
    }

    [Fact]
    public async Task EachReminderNumber_PublishesItsOwnEvent()
    {
        SeedCompany();
        var f = SeedInterview();
        var chat = new RecordingChatNotifier();
        var service = BuildWithChat(chat);

        await service.SendReminders(End.AddHours(24));
        await service.SendReminders(End.AddHours(72));

        Assert.Equal([1, 2], chat.Events.Select(x => x.ReminderNumber));
        Assert.All(chat.Events, x => Assert.Equal(ChatEventKindConstants.FeedbackOverdue, x.Kind));
    }

    [Fact]
    public async Task NotYetDue_AlreadySubmitted_OrDisabled_PublishNothing()
    {
        SeedCompany(hours: 24);
        var f = SeedInterview();
        var chat = new RecordingChatNotifier();

        await BuildWithChat(chat).SendReminders(End.AddHours(23));
        SeedScorecard(f, ScorecardSubmissionStatusConstants.Submitted);
        await BuildWithChat(chat).SendReminders(End.AddHours(30));

        Assert.Empty(chat.Events);
    }

    [Fact]
    public async Task AReminderWhoseEmailFailed_PublishesNothing_UntilTheRetrySucceeds()
    {
        SeedCompany();
        SeedInterview();
        var chat = new RecordingChatNotifier();
        var flaky = new FailingOnceSender();

        await BuildWithChat(chat, flaky).SendReminders(End.AddHours(24));
        Assert.Empty(chat.Events);

        await BuildWithChat(chat, flaky).SendReminders(End.AddHours(25));
        Assert.Single(chat.Events);
    }

    [Fact]
    public async Task WithoutAChatNotifier_TheRemindersStillGoOut()
    {
        SeedCompany();
        SeedInterview();

        var sent = await Build().SendReminders(End.AddHours(24));

        Assert.Equal(1, sent);
    }
}
