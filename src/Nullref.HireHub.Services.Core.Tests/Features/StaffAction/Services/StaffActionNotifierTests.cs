using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.Services.Core.Features.Automation.Services;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.StaffAction.Models;
using Nullref.HireHub.Services.Core.Features.StaffAction.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.StaffAction.Services;

/// <summary>Chunk 51 - who gets the two emails, what they say (and never say), and that every recipient's link is their own.</summary>
public class StaffActionNotifierTests : StaffActionTestBase
{
    private const string Compensation = "150000";

    private async Task<(Guid TicketId, Guid OfferId)> Submit(IStaffActionNotifier notifier, Guid? ticketId = null)
    {
        ticketId ??= SeedTicket().TicketId;
        SignInAsAdmin();
        var offers = OffersWithNotifier(notifier);
        var offer = await offers.Create(ticketId.Value, new SaveOfferModel { CompensationAmount = 150000m, CompensationCurrency = "USD", StartDate = new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc) });
        Sender.Sent.Clear();
        await offers.SubmitForApproval(ticketId.Value, new SubmitForApprovalOfferModel { OfferId = offer.Id });
        return (ticketId.Value, offer.Id);
    }

    private static HashSet<string> Set(params string[] emails) => emails.ToHashSet();

    private HashSet<string> Recipients() => Sender.Sent.Select(x => x.ToEmail).ToHashSet();

    // ---- Offer submitted for approval ----

    [Fact]
    public async Task SubmitForApproval_EmailsOnlyActiveApprovers_NotTheSubmitterNorPeopleWithoutThePermission()
    {
        var approverA = NewApprover();
        var approverB = NewApprover();
        var recruiterOnly = NewUser(PermissionConstants.ExtendOffer, PermissionConstants.ViewCandidates);
        var inactive = NewApprover();
        using (var context = OpenTenantContext())
        {
            context.UserAccount.Single(x => x.UserId == inactive).IsActive = false;
            context.SaveChanges();
        }
        var notifier = BuildNotifier();

        // The admin (has ApproveOffer through the Admin role) submits: they are the submitter and get nothing.
        await Submit(notifier);

        Assert.Equal(Set(EmailOf(approverA), EmailOf(approverB)), Recipients());
        Assert.DoesNotContain(EmailOf(recruiterOnly), Recipients());
        Assert.DoesNotContain(EmailOf(inactive), Recipients());
    }

    [Fact]
    public async Task SubmitForApproval_TheEmailNamesCandidateJobAndStart_HasBothLinks_AndNeverTheCompensation()
    {
        var approver = NewApprover();
        var notifier = BuildNotifier();

        var (_, offerId) = await Submit(notifier);

        var (to, subject, body) = Assert.Single(Sender.Sent);
        Assert.Equal(EmailOf(approver), to);
        Assert.Contains("Ada Lovelace", subject);
        Assert.Contains("Candidate: Ada Lovelace", body);
        Assert.Contains("Job: Staff Engineer", body);
        Assert.Contains("Planned start date: November 2, 2026", body);
        Assert.Contains($"Approve: {BaseUrl}/act/{Slug}#token=", body);
        Assert.Contains($"Reject: {BaseUrl}/act/{Slug}#token=", body);
        Assert.Contains("decision=approve", body);
        Assert.Contains("decision=reject", body);
        Assert.Contains("72 hours", body);

        // Compensation appears nowhere: not the number, not the currency, not the word.
        Assert.DoesNotContain(Compensation, body + subject);
        Assert.DoesNotContain("150,000", body + subject);
        Assert.DoesNotContain("USD", body + subject);
        Assert.DoesNotContain("ompensation:", body + subject);

        // Both links carry the one token issued to this person, for this offer.
        var token = ExtractToken(body, "Approve");
        Assert.Equal(token, ExtractToken(body, "Reject"));
        var row = TokenRow(token);
        Assert.Equal(approver, row.UserId);
        Assert.Equal(offerId, row.SubjectId);
        Assert.Equal(StaffActionPurposeConstants.OfferDecision, row.Purpose);
        Assert.DoesNotContain(token, row.TokenHash);
    }

    [Fact]
    public async Task SubmitForApproval_EveryRecipientGetsTheirOwnToken_ThatWorksOnlyForThem()
    {
        var approverA = NewApprover();
        var approverB = NewApprover();
        var notifier = BuildNotifier();
        var (_, offerId) = await Submit(notifier);

        var tokens = Sender.Sent.ToDictionary(x => x.ToEmail, x => ExtractToken(x.Body, "Approve"));
        Assert.Equal(2, tokens.Values.Distinct().Count());
        Assert.Equal(approverA, TokenRow(tokens[EmailOf(approverA)]).UserId);
        Assert.Equal(approverB, TokenRow(tokens[EmailOf(approverB)]).UserId);

        // A uses their link: the offer is approved as A, and B's link is then dead.
        var service = BuildTokens();
        var result = await service.Execute(new ExecuteStaffActionModel { Token = tokens[EmailOf(approverA)], Decision = StaffActionDecisionConstants.Approve });
        Assert.True(result.Succeeded);
        Assert.Equal(approverA, OfferRow(offerId).ApprovedByUserId);
        Assert.Equal(StaffActionStateConstants.NoLongerValid, (await service.Resolve(new ResolveStaffActionModel { Token = tokens[EmailOf(approverB)] })).State);
    }

    [Fact]
    public async Task SubmitForApproval_LeavesOutAnApproverBlockedBySeparationOfDuties()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var free = NewApprover();
        var conflicted = NewApprover();
        // conflicted submitted a scorecard on this ticket
        var scorecards = GetService<Nullref.HireHub.Services.Core.Features.Scorecard.Services.ScorecardService>();
        var scorecard = await scorecards.Create(jobId, new Nullref.HireHub.Services.Core.Features.Scorecard.Models.SaveScorecardModel { Name = "S" });
        var category = await scorecards.AddCategory(scorecard.Id, new Nullref.HireHub.Services.Core.Features.Scorecard.Models.SaveScorecardCategoryModel { Name = "C", DisplayOrder = 0 });
        var attribute = await scorecards.AddAttribute(category.Id, new Nullref.HireHub.Services.Core.Features.Scorecard.Models.SaveScorecardAttributeModel { Name = "A", DisplayOrder = 0 });
        Guid panelId;
        using (var context = OpenTenantContext())
        {
            var panel = new TenantEntity.InterviewPanel { TicketId = ticketId, ScheduledStart = DateTime.UtcNow.AddDays(1), ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1) };
            context.InterviewPanel.Add(panel);
            context.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = panel.Id, UserId = conflicted });
            context.SaveChanges();
            panelId = panel.Id;
        }
        var kit = await GetService<Nullref.HireHub.Services.Core.Features.Scorecard.Services.InterviewKitService>()
            .Create(panelId, new Nullref.HireHub.Services.Core.Features.Scorecard.Models.SaveInterviewKitModel { FocusAttributeIds = [attribute.Id] });
        SignInAs(conflicted);
        await GetService<Nullref.HireHub.Services.Core.Features.Scorecard.Services.ScorecardSubmissionService>(GetJobAuthorizationService())
            .CreateOrUpdateMine(kit.Id, new Nullref.HireHub.Services.Core.Features.Scorecard.Models.SaveScorecardSubmissionModel
            {
                Ratings = [new Nullref.HireHub.Services.Core.Features.Scorecard.Models.ScorecardSubmissionRatingModel { ScorecardAttributeId = attribute.Id, Rating = ScorecardRatingConstants.Yes }],
            });

        await Submit(BuildNotifier(), ticketId);

        Assert.Equal(Set(EmailOf(free)), Recipients());
    }

    [Fact]
    public async Task SubmitForApproval_AJobWithDesignatedApprovers_GoesOnlyToThem()
    {
        var designated = NewApprover();
        var otherApprover = NewApprover();
        var (_, jobId, ticketId) = SeedTicket();
        Ctx.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, JobRole = JobRoleConstants.Approver, UserId = designated });
        Ctx.SaveChanges();

        await Submit(BuildNotifier(), ticketId);

        Assert.Equal(Set(EmailOf(designated)), Recipients());
        Assert.DoesNotContain(EmailOf(otherApprover), Recipients());
    }

    [Fact]
    public async Task SubmitForApproval_ADesignatedApproverWhoCannotApprove_IsNotEmailed_AndNobodyElseIsEitherInstead()
    {
        NewApprover();
        var cannotApprove = NewUser(PermissionConstants.ViewCandidates);
        var (_, jobId, ticketId) = SeedTicket();
        Ctx.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, JobRole = JobRoleConstants.Approver, UserId = cannotApprove });
        Ctx.SaveChanges();

        await Submit(BuildNotifier(), ticketId);

        Assert.Empty(Sender.Sent);
    }

    [Fact]
    public async Task SubmitForApproval_AConfidentialJob_GoesOnlyToApproversWhoMaySeeIt()
    {
        var sees = NewUser(PermissionConstants.ApproveOffer, PermissionConstants.ViewConfidentialJobs, PermissionConstants.ViewCandidates);
        var blind = NewApprover();
        var (_, jobId, ticketId) = SeedTicket();
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == jobId).IsConfidential = true;
            context.SaveChanges();
        }

        await Submit(BuildNotifier(), ticketId);

        Assert.Equal(Set(EmailOf(sees)), Recipients());
    }

    [Fact]
    public async Task SubmitForApproval_WithoutAPublicSiteBaseUrl_StillSubmitsAndSendsNothing()
    {
        NewApprover();
        var (ticketId, offerId) = await Submit(BuildNotifier(baseUrl: ""));

        Assert.Empty(Sender.Sent);
        Assert.Equal(OfferStatusConstants.PendingApproval, OfferRow(offerId).Status);
        Assert.Empty(OpenTenantContext().StaffActionToken);
    }

    [Fact]
    public async Task SubmitForApproval_WhenTheEmailSenderFails_TheSubmissionStillSucceeds()
    {
        NewApprover();
        var notifier = BuildNotifier(sender: new ThrowingSender());

        var (_, offerId) = await Submit(notifier);

        Assert.Equal(OfferStatusConstants.PendingApproval, OfferRow(offerId).Status);
    }

    [Fact]
    public async Task SubmitForApproval_WhenTheNotifierItselfThrows_TheSubmissionStillSucceeds()
    {
        var (ticketId, _, _) = (SeedTicket().TicketId, 0, 0);
        SignInAsAdmin();
        var offers = OffersWithNotifier(new ExplodingNotifier());
        var offer = await offers.Create(ticketId, new SaveOfferModel { CompensationAmount = 1m, CompensationCurrency = "USD", StartDate = DateTime.UtcNow.AddDays(3) });

        var submitted = await offers.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id });

        Assert.Equal(OfferStatusConstants.PendingApproval, submitted.Status);
    }

    [Fact]
    public async Task SubmitForApproval_WithNoNotifier_SendsNothing()
    {
        NewApprover();
        var (_, jobId, ticketId) = SeedTicket();
        SignInAsAdmin();
        var offers = PlainOffers();
        var offer = await offers.Create(ticketId, new SaveOfferModel { CompensationAmount = 1m, CompensationCurrency = "USD", StartDate = DateTime.UtcNow.AddDays(3) });

        await offers.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id });

        Assert.Empty(Sender.Sent);
    }

    private sealed class ThrowingSender : IEmailSender
    {
        public Task Send(string toEmail, string subject, string body) => throw new InvalidOperationException("SES is down");
    }

    private sealed class ExplodingNotifier : IStaffActionNotifier
    {
        public Task<int> NotifyOfferSubmittedForApproval(Guid offerId) => throw new InvalidOperationException("boom");
        public Task<int> NotifyHiringManagersForReview(Guid ticketId) => throw new InvalidOperationException("boom");
    }

    // ---- Candidate ready for review ----

    private (Guid TicketId, Guid JobId, Guid ManagerId) TicketWithManager()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var manager = NewUser(PermissionConstants.ViewCandidates);
        Ctx.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, JobRole = JobRoleConstants.HiringManager, UserId = manager });
        Ctx.SaveChanges();
        return (ticketId, jobId, manager);
    }

    [Fact]
    public async Task Review_EmailsTheHiringManagers_WithAnAdvanceLinkAndAnOpenLink_ButNoRejectLink()
    {
        var (ticketId, jobId, manager) = TicketWithManager();
        var observer = NewUser(PermissionConstants.ViewCandidates);
        var recruiter = NewUser(PermissionConstants.ViewCandidates);
        Ctx.JobRoleActor.AddRange(
            new TenantEntity.JobRoleActor { JobId = jobId, JobRole = JobRoleConstants.Observer, UserId = observer },
            new TenantEntity.JobRoleActor { JobId = jobId, JobRole = JobRoleConstants.Recruiter, UserId = recruiter });
        Ctx.SaveChanges();
        var notifier = BuildNotifier();

        var sent = await notifier.NotifyHiringManagersForReview(ticketId);

        Assert.Equal(1, sent);
        var (to, subject, body) = Assert.Single(Sender.Sent);
        Assert.Equal(EmailOf(manager), to);
        Assert.Contains("Ada Lovelace", subject);
        Assert.Contains("Advance to Screening: " + BaseUrl + "/act/" + Slug + "#token=", body);
        Assert.Contains("decision=advance", body);
        Assert.Contains($"Open in HireHub: {BaseUrl}/tickets/{ticketId}", body);
        Assert.DoesNotContain("Reject:", body);
        Assert.DoesNotContain("decision=reject", body);
        Assert.DoesNotContain("USD", body);

        var row = TokenRow(ExtractToken(body, "Advance to Screening"));
        Assert.Equal(manager, row.UserId);
        Assert.Equal(ticketId, row.SubjectId);
        Assert.Equal(StaffActionPurposeConstants.TicketAdvance, row.Purpose);
        Assert.Equal(StageIds()[0], row.StageId);
        Assert.Equal(StageIds()[1], row.TargetStageId);
    }

    [Fact]
    public async Task Review_WhenTheNextStageIsNotAnOrdinaryOne_SendsOnlyTheOpenLink()
    {
        var (ticketId, jobId, manager) = TicketWithManager();
        var stages = StageIds();
        // "Offer" is the last ordinary stage: the next one is Hired, which needs an opening, so it stays in the app.
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == ticketId).CurrentStageId = stages[3];
            context.SaveChanges();
        }
        var notifier = BuildNotifier();

        var sent = await notifier.NotifyHiringManagersForReview(ticketId);

        Assert.Equal(1, sent);
        var body = Sender.Sent.Single().Body;
        Assert.DoesNotContain("Advance to", body);
        Assert.DoesNotContain("#token=", body);
        Assert.Contains($"/tickets/{ticketId}", body);
        Assert.Empty(OpenTenantContext().StaffActionToken);
    }

    [Fact]
    public async Task Review_AJobWithNoHiringManager_SendsNothing()
    {
        var (_, _, ticketId) = SeedTicket();
        NewApprover();

        Assert.Equal(0, await BuildNotifier().NotifyHiringManagersForReview(ticketId));
        Assert.Empty(Sender.Sent);
    }

    [Fact]
    public async Task Review_WithoutAPublicSiteBaseUrl_SendsNothing()
    {
        var (ticketId, _, _) = TicketWithManager();
        Assert.Equal(0, await BuildNotifier(baseUrl: null).NotifyHiringManagersForReview(ticketId));
        Assert.Empty(Sender.Sent);
    }

    [Fact]
    public async Task Review_AnInactiveHiringManager_IsSkipped()
    {
        var (ticketId, _, manager) = TicketWithManager();
        using (var context = OpenTenantContext())
        {
            context.UserAccount.Single(x => x.UserId == manager).IsActive = false;
            context.SaveChanges();
        }

        Assert.Equal(0, await BuildNotifier().NotifyHiringManagersForReview(ticketId));
    }

    [Fact]
    public async Task Review_TheAdvanceLinkWorksEndToEnd_AndTheEmailedTokenIsTheOnlyWayIn()
    {
        var (ticketId, _, manager) = TicketWithManager();
        var tokens = BuildTokens();
        await BuildNotifier(tokens).NotifyHiringManagersForReview(ticketId);
        var token = ExtractToken(Sender.Sent.Single().Body, "Advance to Screening");

        var result = await tokens.Execute(new ExecuteStaffActionModel { Token = token, Decision = StaffActionDecisionConstants.Advance });

        Assert.True(result.Succeeded);
        Assert.Equal(StageIds()[1], CurrentStageOf(ticketId));
    }

    // ---- The automation action ----

    [Fact]
    public async Task TheAutomationAction_EmailHiringManagerForReview_SendsTheReviewEmail()
    {
        var (ticketId, _, manager) = TicketWithManager();
        Guid ruleId;
        using (var context = OpenTenantContext())
        {
            var rule = new TenantEntity.AutomationRule { Name = "review", TriggerKind = AutomationTriggerKindConstants.TicketEnteredStage, IsActive = true };
            context.AutomationRule.Add(rule);
            context.AutomationAction.Add(new TenantEntity.AutomationAction
            {
                AutomationRuleId = rule.Id,
                ActionKind = AutomationActionKindConstants.EmailHiringManagerForReview,
                Config = new TenantEntity.AutomationActionConfig(),
                Ordinal = 0,
            });
            context.SaveChanges();
            ruleId = rule.Id;
        }
        var services = new ServiceCollection();
        services.AddSingleton<IStaffActionNotifier>(BuildNotifier());
        var executor = GetService<AutomationActionExecutionService>(GetTicketEmailService(), services.BuildServiceProvider());

        var results = await executor.Execute(ruleId, ticketId: ticketId, candidateId: null, isAutomationOriginated: false);

        Assert.True(Assert.Single(results).Succeeded);
        Assert.Equal(EmailOf(manager), Assert.Single(Sender.Sent).ToEmail);
    }

    [Fact]
    public async Task TheAutomationAction_WithoutATicket_RecordsAFailureRatherThanThrowing()
    {
        Guid ruleId;
        using (var context = OpenTenantContext())
        {
            var rule = new TenantEntity.AutomationRule { Name = "review", TriggerKind = AutomationTriggerKindConstants.CandidateCreated, IsActive = true };
            context.AutomationRule.Add(rule);
            context.AutomationAction.Add(new TenantEntity.AutomationAction
            {
                AutomationRuleId = rule.Id,
                ActionKind = AutomationActionKindConstants.EmailHiringManagerForReview,
                Config = new TenantEntity.AutomationActionConfig(),
                Ordinal = 0,
            });
            context.SaveChanges();
            ruleId = rule.Id;
        }
        var services = new ServiceCollection();
        services.AddSingleton<IStaffActionNotifier>(BuildNotifier());
        var executor = GetService<AutomationActionExecutionService>(GetTicketEmailService(), services.BuildServiceProvider());

        var results = await executor.Execute(ruleId, ticketId: null, candidateId: Guid.NewGuid(), isAutomationOriginated: false);

        Assert.False(Assert.Single(results).Succeeded);
        Assert.Empty(Sender.Sent);
    }

    [Fact]
    public void TheNewEnumValues_AreExplicitAndNeverReused()
    {
        Assert.Equal(7, (int)AutomationActionKindConstants.EmailHiringManagerForReview);
        Assert.Equal(7, (int)PurposeCodeConstants.EmailLinkAction);
        Assert.Equal(0, (int)StaffActionPurposeConstants.OfferDecision);
        Assert.Equal(1, (int)StaffActionPurposeConstants.TicketAdvance);
    }
}
