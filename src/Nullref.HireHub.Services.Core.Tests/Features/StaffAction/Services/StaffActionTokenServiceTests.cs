using Microsoft.Extensions.DependencyInjection;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Services;
using Nullref.HireHub.Services.Core.Features.StaffAction.Models;
using Nullref.HireHub.Services.Core.Features.StaffAction.Services;
using Nullref.HireHub.Services.Core.Features.Workflow.Models;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.StaffAction.Services;

/// <summary>Chunk 51 - the token itself: issue, hashing, resolve (read only), and execute for an offer decision and a ticket
/// advance. The security cases are the point: replay, expiry, forged and cross-tenant tokens, the wrong person, a permission
/// revoked after the email went out, separation of duties, an offer or ticket that changed underneath the link, and the
/// guarantee that looking at a link changes nothing.</summary>
public class StaffActionTokenServiceTests : StaffActionTestBase
{
    private static ResolveStaffActionModel Resolve(string token) => new() { Token = token };

    private static ExecuteStaffActionModel Do(string token, StaffActionDecisionConstants decision, string? comment = null)
        => new() { Token = token, Decision = decision, Comment = comment };

    /// <summary>A pending offer plus an approver holding a link for it.</summary>
    private async Task<(StaffActionTokenService Service, Guid UserId, Guid OfferId, Guid TicketId, string Token)> ApproverWithLink()
    {
        var (_, _, ticketId) = SeedTicket();
        var offerId = await PendingOffer(ticketId);
        var approver = NewApprover();
        var service = BuildTokens();
        var token = await service.Issue(StaffActionPurposeConstants.OfferDecision, approver, offerId);
        return (service, approver, offerId, ticketId, token);
    }

    /// <summary>A ticket in stage New whose Hiring Manager holds an advance link to Screening.</summary>
    private async Task<(StaffActionTokenService Service, Guid ManagerId, Guid JobId, Guid TicketId, string Token, List<Guid> Stages)> ManagerWithLink()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var stages = StageIds();
        var manager = NewUser(PermissionConstants.ViewCandidates);
        Ctx.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, JobRole = JobRoleConstants.HiringManager, UserId = manager });
        Ctx.SaveChanges();
        var service = BuildTokens();
        var token = await service.Issue(StaffActionPurposeConstants.TicketAdvance, manager, ticketId, stages[0], stages[1]);
        return (service, manager, jobId, ticketId, token, stages);
    }

    // ---- The token: hashing, lifetime, one live link per person and action ----

    [Fact]
    public async Task Issue_StoresOnlyTheHash_ExpiresIn72Hours_AndNeverStoresThePlainToken()
    {
        var approver = NewApprover();
        var offerId = Guid.NewGuid();
        var service = BuildTokens();

        var token = await service.Issue(StaffActionPurposeConstants.OfferDecision, approver, offerId);

        Assert.True(token.Length >= 43);
        var row = Assert.Single(OpenTenantContext().StaffActionToken.AsNoTracking().ToList());
        Assert.Equal(StaffActionTokenHasher.Hash(token), row.TokenHash);
        Assert.Equal(64, row.TokenHash.Length);
        Assert.DoesNotContain(token, row.TokenHash);
        Assert.Equal(approver, row.UserId);
        Assert.Equal(offerId, row.SubjectId);
        Assert.Null(row.ConsumedAt);
        Assert.InRange((row.ExpiresAt - row.CreatedAt).TotalHours, 71.99, 72.01);
    }

    [Fact]
    public void Hash_IsNotTheCandidateLinkHash_SoTheTwoTokenKindsCannotBeSwapped()
    {
        Assert.NotEqual(CandidateLoginTokenHasher.Hash("abc"), StaffActionTokenHasher.Hash("abc"));
        Assert.Equal(StaffActionTokenHasher.Hash("abc"), StaffActionTokenHasher.Hash("abc"));
    }

    [Fact]
    public async Task Issue_TwoTokensForTheSamePersonAndAction_OnlyTheNewestWorks()
    {
        var (service, approver, offerId, _, first) = await ApproverWithLink();

        var second = await service.Issue(StaffActionPurposeConstants.OfferDecision, approver, offerId);

        Assert.NotEqual(first, second);
        Assert.Equal(StaffActionStateConstants.Expired, (await service.Resolve(Resolve(first))).State);
        Assert.Equal(StaffActionStateConstants.Valid, (await service.Resolve(Resolve(second))).State);
    }

    // ---- Resolve: read only ----

    [Fact]
    public async Task Resolve_ValidOfferLink_ShowsTheOfferIncludingCompensation_AndChangesNothing()
    {
        var (service, approver, offerId, ticketId, token) = await ApproverWithLink();
        var auditBefore = AuditEntries().Count;

        var summary = await service.Resolve(Resolve(token));

        Assert.Equal(StaffActionStateConstants.Valid, summary.State);
        Assert.Equal(StaffActionPurposeConstants.OfferDecision, summary.Purpose);
        Assert.Equal([StaffActionDecisionConstants.Approve, StaffActionDecisionConstants.Reject], summary.AllowedDecisions);
        Assert.Equal("Ada Lovelace", summary.CandidateName);
        Assert.Equal("Staff Engineer", summary.JobTitle);
        Assert.Equal(150000m, summary.CompensationAmount);
        Assert.Equal("USD", summary.CompensationCurrency);
        Assert.False(summary.CompensationHidden);
        Assert.NotNull(summary.StartDate);
        Assert.Equal(ticketId, summary.TicketId);
        Assert.Equal("Test User", summary.ActingAsName);

        // Looking is free: the link is still unused, the offer untouched, nothing audited.
        Assert.Null(TokenRow(token).ConsumedAt);
        Assert.Equal(OfferStatusConstants.PendingApproval, OfferRow(offerId).Status);
        Assert.Equal(auditBefore, AuditEntries().Count);

        // ...and it can be looked at again, any number of times.
        Assert.Equal(StaffActionStateConstants.Valid, (await service.Resolve(Resolve(token))).State);
    }

    [Fact]
    public async Task Resolve_ForAnApproverWithoutViewCompensation_HidesTheCompensation()
    {
        var (_, _, ticketId) = SeedTicket();
        var offerId = await PendingOffer(ticketId);
        var approver = NewUser(PermissionConstants.ApproveOffer, PermissionConstants.ViewCandidates);
        var service = BuildTokens();
        var token = await service.Issue(StaffActionPurposeConstants.OfferDecision, approver, offerId);

        var summary = await service.Resolve(Resolve(token));

        Assert.Equal(StaffActionStateConstants.Valid, summary.State);
        Assert.Null(summary.CompensationAmount);
        Assert.Null(summary.CompensationCurrency);
        Assert.True(summary.CompensationHidden);
    }

    [Fact]
    public async Task Resolve_ValidAdvanceLink_ShowsTheCandidateStageAndNextStage()
    {
        var (service, _, _, ticketId, token, _) = await ManagerWithLink();

        var summary = await service.Resolve(Resolve(token));

        Assert.Equal(StaffActionStateConstants.Valid, summary.State);
        Assert.Equal(StaffActionPurposeConstants.TicketAdvance, summary.Purpose);
        Assert.Equal([StaffActionDecisionConstants.Advance], summary.AllowedDecisions);
        Assert.Equal("New", summary.CurrentStageName);
        Assert.Equal("Screening", summary.NextStageName);
        Assert.Null(summary.CompensationAmount);
        Assert.False(summary.CompensationHidden);
        Assert.Equal(ticketId, summary.TicketId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Resolve_BlankToken_IsAValidationError(string token)
    {
        var service = BuildTokens();
        await Assert.ThrowsAnyAsync<Exception>(() => service.Resolve(Resolve(token)));
    }

    [Fact]
    public async Task Resolve_ForgedTokens_AreInvalidAndShowNothing()
    {
        var (service, _, _, _, token) = await ApproverWithLink();
        var hashOfRealToken = StaffActionTokenHasher.Hash(token);

        var forgeries = new[]
        {
            "not-a-real-token",
            OpaqueTokenGenerator.Generate(),                       // well formed, never issued
            token[..^1] + (token[^1] == 'A' ? 'B' : 'A'),          // one character off
            token.ToUpperInvariant(),                              // case changed
            token + "x",
            hashOfRealToken,                                       // the stored value is not a credential
            token.Replace('-', '+').Replace('_', '/'),             // wrong base64 alphabet
        };

        foreach (var forged in forgeries.Where(x => x != token)) // (the alphabet swap can be a no-op for a token with no - or _)
        {
            var summary = await service.Resolve(Resolve(forged));
            Assert.Equal(StaffActionStateConstants.Invalid, summary.State);
            AssertShowsNothing(summary);
        }

        Assert.Equal(StaffActionStateConstants.Valid, (await service.Resolve(Resolve(token))).State);
    }

    [Fact]
    public async Task Execute_ForgedToken_IsInvalid_ChangesNothing_AndWritesNoAuditEntry()
    {
        var (service, _, offerId, _, _) = await ApproverWithLink();
        var auditBefore = AuditEntries().Count;

        var result = await service.Execute(Do(OpaqueTokenGenerator.Generate(), StaffActionDecisionConstants.Approve));

        Assert.False(result.Succeeded);
        Assert.Equal(StaffActionStateConstants.Invalid, result.State);
        Assert.Equal(OfferStatusConstants.PendingApproval, OfferRow(offerId).Status);
        Assert.Equal(auditBefore, AuditEntries().Count);
    }

    [Fact]
    public async Task Resolve_ATokenOfAnotherTenant_IsInvalid()
    {
        var (_, _, _, _, token) = await ApproverWithLink();

        // A second tenant: its own schema (a separate in-memory database) and its own context.
        var otherTenantId = Guid.NewGuid();
        var otherOptions = new DbContextOptionsBuilder<TenantDataContextType>().UseInMemoryDatabase($"tenant-other-{Guid.NewGuid():N}").Options;
        using (var seed = TenantDataContextType.Create(otherOptions, otherTenantId))
        {
            seed.Database.EnsureCreated();
            await new TenantSeedDataService().Seed(seed);
        }
        var otherUserContext = new UserContextModel { TenantId = otherTenantId };
        var otherConfig = new ServiceConfiguration(TenantDataContextType.Create(otherOptions, otherTenantId), NullLoggerFactory.Instance, otherUserContext);
        var services = new ServiceCollection();
        var otherService = new StaffActionTokenService(
            otherConfig,
            new Nullref.HireHub.Services.Core.Features.Authorization.Services.JobAuthorizationService(otherConfig, new Nullref.HireHub.Services.Core.Features.UserAccount.Services.UserAccountService(otherConfig, OpenAdminContext())),
            new AuditService(otherConfig),
            new Nullref.HireHub.Services.Core.Features.Workflow.Services.TransitionRuleEvaluationService(otherConfig),
            services.BuildServiceProvider());

        var summary = await otherService.Resolve(Resolve(token));
        var result = await otherService.Execute(Do(token, StaffActionDecisionConstants.Approve));

        Assert.Equal(StaffActionStateConstants.Invalid, summary.State);
        AssertShowsNothing(summary);
        Assert.Equal(StaffActionStateConstants.Invalid, result.State);
    }

    [Fact]
    public async Task Resolve_WithNoTenantResolved_IsInvalid()
    {
        var (service, _, _, _, token) = await ApproverWithLink();
        userContext.TenantId = Guid.Empty;
        try
        {
            Assert.Equal(StaffActionStateConstants.Invalid, (await service.Resolve(Resolve(token))).State);
        }
        finally
        {
            userContext.TenantId = TenantId;
        }
    }

    [Fact]
    public async Task Resolve_ExpiredLink_SaysExpiredAndShowsNothing()
    {
        var (service, _, _, _, token) = await ApproverWithLink();
        ChangeToken(token, x => x.ExpiresAt = DateTime.UtcNow.AddMinutes(-1));

        var summary = await service.Resolve(Resolve(token));

        Assert.Equal(StaffActionStateConstants.Expired, summary.State);
        AssertShowsNothing(summary);
    }

    [Fact]
    public async Task Resolve_UsedLink_SaysUsedAndShowsNothing()
    {
        var (service, _, _, _, token) = await ApproverWithLink();
        await service.Execute(Do(token, StaffActionDecisionConstants.Approve));

        var summary = await service.Resolve(Resolve(token));

        Assert.Equal(StaffActionStateConstants.Used, summary.State);
        AssertShowsNothing(summary);
    }

    private static void AssertShowsNothing(StaffActionSummaryModel summary)
    {
        Assert.Null(summary.Purpose);
        Assert.Empty(summary.AllowedDecisions);
        Assert.Null(summary.CandidateName);
        Assert.Null(summary.JobTitle);
        Assert.Null(summary.ActingAsName);
        Assert.Null(summary.CompensationAmount);
        Assert.Null(summary.StartDate);
        Assert.Null(summary.TicketId);
        Assert.Null(summary.ExpiresAtUtc);
    }

    // ---- Execute: an offer decision ----

    [Fact]
    public async Task Approve_RunsAsTheLinkOwner_ConsumesTheLink_AndAuditsItAsAnEmailLinkAction()
    {
        var (service, approver, offerId, ticketId, token) = await ApproverWithLink();
        var admin = SignInAsAdmin(); // someone else is the ambient user of this request
        var auditBefore = AuditEntries().Count;

        userContext.IpAddress = "203.0.113.7";
        var result = await service.Execute(Do(token, StaffActionDecisionConstants.Approve));

        Assert.True(result.Succeeded);
        Assert.Equal("Approved", result.Outcome);
        Assert.Equal(ticketId, result.TicketId);

        var offer = OfferRow(offerId);
        Assert.Equal(OfferStatusConstants.Approved, offer.Status);
        Assert.Equal(approver, offer.ApprovedByUserId); // the link owner, not the ambient admin

        var row = TokenRow(token);
        Assert.NotNull(row.ConsumedAt);
        Assert.Equal("203.0.113.7", row.ConsumedIp);
        Assert.Equal(admin, userContext.UserId); // the ambient user is put back

        var emailEntry = Assert.Single(AuditEntries().Where(x => x.PurposeCode == PurposeCodeConstants.EmailLinkAction));
        Assert.Equal(approver, emailEntry.ActorUserId);
        Assert.Equal(AuditResultConstants.Success, emailEntry.Result);
        Assert.Equal(AuditSubjectTypeConstants.Candidate, emailEntry.SubjectType);
        Assert.True(AuditEntries().Count > auditBefore + 1); // OfferService's own entry is there too
        Assert.All(AuditEntries().Skip(auditBefore), x => Assert.Equal(approver, x.ActorUserId));
    }

    [Fact]
    public async Task Reject_RecordsTheCommentAsTheReason_AndAFixedSentenceWhenBlank()
    {
        var (_, _, ticketId) = SeedTicket();
        var offerA = await PendingOffer(ticketId);
        var approver = NewApprover();
        var service = BuildTokens();
        var tokenA = await service.Issue(StaffActionPurposeConstants.OfferDecision, approver, offerA);

        var withComment = await service.Execute(Do(tokenA, StaffActionDecisionConstants.Reject, "  Over budget  "));

        Assert.True(withComment.Succeeded);
        Assert.Equal("Rejected", withComment.Outcome);
        Assert.Equal(OfferStatusConstants.Rejected, OfferRow(offerA).Status);
        Assert.Equal("Over budget", OfferRow(offerA).RejectionReason);
        Assert.Equal(approver, OfferRow(offerA).RejectedByUserId);

        var offerB = await PendingOffer(ticketId); // a rejected offer is history: a new one may be raised
        var tokenB = await service.Issue(StaffActionPurposeConstants.OfferDecision, approver, offerB);
        await service.Execute(Do(tokenB, StaffActionDecisionConstants.Reject));
        Assert.Equal(StaffActionTokenService.DefaultRejectionReason, OfferRow(offerB).RejectionReason);
    }

    [Fact]
    public async Task Replay_TheSameLinkTwice_ChangesNothingTheSecondTime_AndIsAuditedAsDenied()
    {
        var (service, approver, offerId, _, token) = await ApproverWithLink();
        await service.Execute(Do(token, StaffActionDecisionConstants.Approve));
        var approvedAt = OfferRow(offerId).ApprovedAt;

        var replay = await service.Execute(Do(token, StaffActionDecisionConstants.Reject, "sneaky"));

        Assert.False(replay.Succeeded);
        Assert.Equal(StaffActionStateConstants.Used, replay.State);
        Assert.Equal(OfferStatusConstants.Approved, OfferRow(offerId).Status);
        Assert.Equal(approvedAt, OfferRow(offerId).ApprovedAt);
        Assert.Null(OfferRow(offerId).RejectionReason);

        var denied = Assert.Single(AuditEntries().Where(x => x.Result == AuditResultConstants.Denied));
        Assert.Equal(PurposeCodeConstants.EmailLinkAction, denied.PurposeCode);
        Assert.Equal(approver, denied.ActorUserId);
    }

    [Fact]
    public async Task Execute_ExpiredLink_DoesNothing()
    {
        var (service, _, offerId, _, token) = await ApproverWithLink();
        ChangeToken(token, x => x.ExpiresAt = DateTime.UtcNow.AddSeconds(-1));

        var result = await service.Execute(Do(token, StaffActionDecisionConstants.Approve));

        Assert.False(result.Succeeded);
        Assert.Equal(StaffActionStateConstants.Expired, result.State);
        Assert.Equal(OfferStatusConstants.PendingApproval, OfferRow(offerId).Status);
        Assert.Null(TokenRow(token).ConsumedAt);
    }

    [Fact]
    public async Task Execute_TheLinkIsBoundToItsOwnerNotToWhoeverIsSignedIn()
    {
        // The link was issued to a person WITHOUT the permission; a signed-in admin using it makes no difference.
        var (_, _, ticketId) = SeedTicket();
        var offerId = await PendingOffer(ticketId);
        var nobody = NewUser(PermissionConstants.ViewCandidates);
        var service = BuildTokens();
        var token = await service.Issue(StaffActionPurposeConstants.OfferDecision, nobody, offerId);

        SignInAsAdmin();
        var result = await service.Execute(Do(token, StaffActionDecisionConstants.Approve));

        Assert.False(result.Succeeded);
        Assert.Equal(StaffActionStateConstants.NoLongerValid, result.State);
        Assert.Equal(OfferStatusConstants.PendingApproval, OfferRow(offerId).Status);
    }

    [Fact]
    public async Task Execute_ALinkIsScopedToItsOneOffer_NotToOthersOfTheSamePerson()
    {
        var (_, _, ticketA) = SeedTicket();
        var offerA = await PendingOffer(ticketA);
        var (_, _, ticketB) = SeedTicket("Grace", "Hopper", "Data Scientist");
        var offerB = await PendingOffer(ticketB);
        var approver = NewApprover();
        var service = BuildTokens();
        var tokenForA = await service.Issue(StaffActionPurposeConstants.OfferDecision, approver, offerA);

        await service.Execute(Do(tokenForA, StaffActionDecisionConstants.Approve));

        Assert.Equal(OfferStatusConstants.Approved, OfferRow(offerA).Status);
        Assert.Equal(OfferStatusConstants.PendingApproval, OfferRow(offerB).Status);
    }

    [Fact]
    public async Task Execute_ADecisionThatDoesNotBelongToTheLink_IsRefusedAndDoesNotBurnTheLink()
    {
        var (service, _, offerId, _, offerToken) = await ApproverWithLink();

        await Assert.ThrowsAsync<RequestValidationException>(() => service.Execute(Do(offerToken, StaffActionDecisionConstants.Advance)));

        Assert.Null(TokenRow(offerToken).ConsumedAt);
        Assert.Equal(OfferStatusConstants.PendingApproval, OfferRow(offerId).Status);

        var (advanceService, _, _, ticketId, advanceToken, stages) = await ManagerWithLink();
        await Assert.ThrowsAsync<RequestValidationException>(() => advanceService.Execute(Do(advanceToken, StaffActionDecisionConstants.Approve)));
        await Assert.ThrowsAsync<RequestValidationException>(() => advanceService.Execute(Do(advanceToken, StaffActionDecisionConstants.Reject)));
        Assert.Null(TokenRow(advanceToken).ConsumedAt);
        Assert.Equal(stages[0], CurrentStageOf(ticketId));
    }

    [Fact]
    public async Task Execute_AnUndefinedDecision_IsAValidationError()
    {
        var (service, _, _, _, token) = await ApproverWithLink();
        await Assert.ThrowsAnyAsync<Exception>(() => service.Execute(Do(token, (StaffActionDecisionConstants)99)));
        Assert.Null(TokenRow(token).ConsumedAt);
    }

    [Fact]
    public async Task Execute_PermissionRevokedAfterTheEmailWentOut_NoLongerWorks()
    {
        var (service, approver, offerId, _, token) = await ApproverWithLink();
        using (var context = OpenTenantContext())
        {
            var roleIds = context.UserAccount.Single(u => u.UserId == approver).RoleList;
            var role = context.Role.ToList().Single(x => roleIds.Contains(x.Id));
            role.Permissions = [PermissionConstants.ViewCandidates];
            context.SaveChanges();
        }

        Assert.Equal(StaffActionStateConstants.NoLongerValid, (await service.Resolve(Resolve(token))).State);
        var result = await service.Execute(Do(token, StaffActionDecisionConstants.Approve));

        Assert.False(result.Succeeded);
        Assert.Equal(StaffActionStateConstants.NoLongerValid, result.State);
        Assert.Equal(OfferStatusConstants.PendingApproval, OfferRow(offerId).Status);
        var denied = Assert.Single(AuditEntries().Where(x => x.Result == AuditResultConstants.Denied));
        Assert.Equal(approver, denied.ActorUserId);
    }

    [Fact]
    public async Task Execute_UserDeactivatedAfterTheEmailWentOut_NoLongerWorks()
    {
        var (service, approver, offerId, _, token) = await ApproverWithLink();
        using (var context = OpenTenantContext())
        {
            context.UserAccount.Single(x => x.UserId == approver).IsActive = false;
            context.SaveChanges();
        }

        var result = await service.Execute(Do(token, StaffActionDecisionConstants.Approve));

        Assert.Equal(StaffActionStateConstants.NoLongerValid, result.State);
        Assert.Equal(OfferStatusConstants.PendingApproval, OfferRow(offerId).Status);
    }

    [Fact]
    public async Task Execute_ApproverWhoSubmittedAScorecardOnTheTicket_IsBlockedBySeparationOfDuties()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var scorecardService = GetService<Nullref.HireHub.Services.Core.Features.Scorecard.Services.ScorecardService>();
        var scorecard = await scorecardService.Create(jobId, new Nullref.HireHub.Services.Core.Features.Scorecard.Models.SaveScorecardModel { Name = "Scorecard" });
        var category = await scorecardService.AddCategory(scorecard.Id, new Nullref.HireHub.Services.Core.Features.Scorecard.Models.SaveScorecardCategoryModel { Name = "Category", DisplayOrder = 0 });
        var attribute = await scorecardService.AddAttribute(category.Id, new Nullref.HireHub.Services.Core.Features.Scorecard.Models.SaveScorecardAttributeModel { Name = "Attribute", DisplayOrder = 0 });

        Guid kitId, panelId;
        using (var context = OpenTenantContext())
        {
            var panel = new TenantEntity.InterviewPanel { TicketId = ticketId, ScheduledStart = DateTime.UtcNow.AddDays(1), ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1) };
            context.InterviewPanel.Add(panel);
            context.SaveChanges();
            panelId = panel.Id;
        }
        kitId = (await GetService<Nullref.HireHub.Services.Core.Features.Scorecard.Services.InterviewKitService>()
            .Create(panelId, new Nullref.HireHub.Services.Core.Features.Scorecard.Models.SaveInterviewKitModel { FocusAttributeIds = [attribute.Id] })).Id;

        var conflicted = NewUser(PermissionConstants.ApproveOffer, PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);
        using (var context = OpenTenantContext())
        {
            context.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = panelId, UserId = conflicted });
            context.SaveChanges();
        }
        SignInAs(conflicted);
        await GetService<Nullref.HireHub.Services.Core.Features.Scorecard.Services.ScorecardSubmissionService>(GetJobAuthorizationService())
            .CreateOrUpdateMine(kitId, new Nullref.HireHub.Services.Core.Features.Scorecard.Models.SaveScorecardSubmissionModel
            {
                Ratings = [new Nullref.HireHub.Services.Core.Features.Scorecard.Models.ScorecardSubmissionRatingModel { ScorecardAttributeId = attribute.Id, Rating = ScorecardRatingConstants.Yes }],
            });

        var offerId = await PendingOffer(ticketId);
        var service = BuildTokens();
        var token = await service.Issue(StaffActionPurposeConstants.OfferDecision, conflicted, offerId);

        Assert.Equal(StaffActionStateConstants.NoLongerValid, (await service.Resolve(Resolve(token))).State);
        var approve = await service.Execute(Do(token, StaffActionDecisionConstants.Approve));
        var reject = await service.Execute(Do(token, StaffActionDecisionConstants.Reject));

        Assert.Equal(StaffActionStateConstants.NoLongerValid, approve.State);
        Assert.Equal(StaffActionStateConstants.NoLongerValid, reject.State);
        Assert.Equal(OfferStatusConstants.PendingApproval, OfferRow(offerId).Status);
    }

    [Fact]
    public async Task Execute_OfferAlreadyDecidedBySomeoneElse_NoLongerWorks()
    {
        var (service, _, offerId, ticketId, token) = await ApproverWithLink();
        var admin = SignInAsAdmin();
        await PlainOffers().Approve(ticketId, new ApproveOfferModel { OfferId = offerId });

        var summary = await service.Resolve(Resolve(token));
        var result = await service.Execute(Do(token, StaffActionDecisionConstants.Reject, "too late"));

        Assert.Equal(StaffActionStateConstants.NoLongerValid, summary.State);
        AssertShowsNothing(summary);
        Assert.Equal(StaffActionStateConstants.NoLongerValid, result.State);
        Assert.Equal(OfferStatusConstants.Approved, OfferRow(offerId).Status);
        Assert.Equal(admin, OfferRow(offerId).ApprovedByUserId);
        Assert.Null(OfferRow(offerId).RejectionReason);
    }

    [Fact]
    public async Task Execute_ConfidentialJobTheApproverCannotSee_NoLongerWorks()
    {
        var (service, _, offerId, _, token) = await ApproverWithLink();
        using (var context = OpenTenantContext())
        {
            context.Job.Single().IsConfidential = true;
            context.SaveChanges();
        }

        Assert.Equal(StaffActionStateConstants.NoLongerValid, (await service.Resolve(Resolve(token))).State);
        Assert.Equal(StaffActionStateConstants.NoLongerValid, (await service.Execute(Do(token, StaffActionDecisionConstants.Approve))).State);
        Assert.Equal(OfferStatusConstants.PendingApproval, OfferRow(offerId).Status);
    }

    [Fact]
    public async Task Execute_WhenTheActionThenFails_TheLinkStaysUsed_AndTheAnswerIsNoLongerValid()
    {
        var (_, _, ticketId) = SeedTicket();
        var offerId = await PendingOffer(ticketId);
        var approver = NewApprover();
        var service = BuildTokens(offers: new ThrowingOffers());
        var token = await service.Issue(StaffActionPurposeConstants.OfferDecision, approver, offerId);

        var result = await service.Execute(Do(token, StaffActionDecisionConstants.Approve));

        Assert.False(result.Succeeded);
        Assert.Equal(StaffActionStateConstants.NoLongerValid, result.State);
        Assert.NotNull(TokenRow(token).ConsumedAt); // fail closed: no second try with the same link
        Assert.Equal(StaffActionStateConstants.Used, (await service.Execute(Do(token, StaffActionDecisionConstants.Approve))).State);
        Assert.Contains(AuditEntries(), x => x.Result == AuditResultConstants.Denied && x.ActorUserId == approver);
    }

    private sealed class ThrowingOffers : IOfferService
    {
        public Task<OfferModel> Approve(Guid ticketId, ApproveOfferModel model) => throw new InvalidOperationException("state changed");
        public Task<OfferModel> Reject(Guid ticketId, RejectOfferModel model) => throw new InvalidOperationException("state changed");
        public Task<ListItemsModel<OfferModel>> List(Guid ticketId) => throw new NotSupportedException();
        public Task<ListItemsModel<PendingApprovalOfferModel>> ListPendingApproval() => throw new NotSupportedException();
        public Task<OfferModel> Get(Guid ticketId, GetOfferModel model) => throw new NotSupportedException();
        public Task<OfferModel> Create(Guid ticketId, SaveOfferModel model) => throw new NotSupportedException();
        public Task<OfferModel> Update(Guid ticketId, UpdateOfferModel model) => throw new NotSupportedException();
        public Task<OfferModel> SubmitForApproval(Guid ticketId, SubmitForApprovalOfferModel model) => throw new NotSupportedException();
        public Task<OfferModel> Extend(Guid ticketId, ExtendOfferModel model) => throw new NotSupportedException();
        public Task<OfferModel> Rescind(Guid ticketId, RescindOfferModel model) => throw new NotSupportedException();
        public Task<PublicOfferModel> GetByToken(string token) => throw new NotSupportedException();
        public Task<PublicOfferModel> Accept(string token, AcceptOfferModel model) => throw new NotSupportedException();
        public Task<PublicOfferModel> Decline(string token, DeclineOfferModel model) => throw new NotSupportedException();
        public Task<PublicOfferModel> AcceptForCandidate(Guid offerId, string candidateEmail, AcceptOfferModel model) => throw new NotSupportedException();
        public Task<PublicOfferModel> DeclineForCandidate(Guid offerId, string candidateEmail, DeclineOfferModel model) => throw new NotSupportedException();
    }

    // ---- Execute: advance a candidate ----

    [Fact]
    public async Task Advance_MovesTheCandidateAsTheLinkOwner_AndConsumesTheLink()
    {
        var (service, manager, _, ticketId, token, stages) = await ManagerWithLink();
        SignInAsAdmin();

        var result = await service.Execute(Do(token, StaffActionDecisionConstants.Advance));

        Assert.True(result.Succeeded);
        Assert.Equal("Moved to Screening", result.Outcome);
        Assert.Equal(stages[1], CurrentStageOf(ticketId));
        using var context = OpenTenantContext();
        var transition = context.TicketStageTransition.Single(x => x.TicketId == ticketId && x.ToStageId == stages[1]);
        Assert.Equal(manager, transition.ActorUserId);
        Assert.False(transition.IsAutomated);
        Assert.NotNull(context.StaffActionToken.Single().ConsumedAt);
        var entry = Assert.Single(context.AuditEntry.Where(x => x.PurposeCode == PurposeCodeConstants.EmailLinkAction));
        Assert.Equal(AuditSubjectTypeConstants.Ticket, entry.SubjectType);
        Assert.Equal(ticketId, entry.SubjectId);
        Assert.Equal(manager, entry.ActorUserId);
    }

    [Fact]
    public async Task Advance_ReplayedLink_DoesNotMoveTheCandidateAgain()
    {
        var (service, _, _, ticketId, token, stages) = await ManagerWithLink();
        await service.Execute(Do(token, StaffActionDecisionConstants.Advance));

        var replay = await service.Execute(Do(token, StaffActionDecisionConstants.Advance));

        Assert.Equal(StaffActionStateConstants.Used, replay.State);
        Assert.Equal(stages[1], CurrentStageOf(ticketId));
    }

    [Fact]
    public async Task Advance_TicketAlreadyMovedElsewhere_NoLongerWorks()
    {
        var (service, _, _, ticketId, token, stages) = await ManagerWithLink();
        SignInAsAdmin();
        await GetTicketService().MoveStage(ticketId, new Nullref.HireHub.Services.Core.Features.Ticket.Models.MoveTicketStageModel { StageId = stages[2] });

        var summary = await service.Resolve(Resolve(token));
        var result = await service.Execute(Do(token, StaffActionDecisionConstants.Advance));

        Assert.Equal(StaffActionStateConstants.NoLongerValid, summary.State);
        AssertShowsNothing(summary);
        Assert.Equal(StaffActionStateConstants.NoLongerValid, result.State);
        Assert.Equal(stages[2], CurrentStageOf(ticketId));
    }

    [Fact]
    public async Task Advance_ManagerLostTheirRoleOnTheJob_NoLongerWorks()
    {
        var (service, manager, jobId, ticketId, token, stages) = await ManagerWithLink();
        Ctx.JobRoleActor.RemoveRange(Ctx.JobRoleActor.Where(x => x.UserId == manager));
        Ctx.SaveChanges();

        var result = await service.Execute(Do(token, StaffActionDecisionConstants.Advance));

        Assert.Equal(StaffActionStateConstants.NoLongerValid, result.State);
        Assert.Equal(stages[0], CurrentStageOf(ticketId));
    }

    [Fact]
    public async Task Advance_UserDeactivated_NoLongerWorks()
    {
        var (service, manager, _, ticketId, token, stages) = await ManagerWithLink();
        using (var context = OpenTenantContext())
        {
            context.UserAccount.Single(x => x.UserId == manager).IsActive = false;
            context.SaveChanges();
        }

        Assert.Equal(StaffActionStateConstants.NoLongerValid, (await service.Execute(Do(token, StaffActionDecisionConstants.Advance))).State);
        Assert.Equal(stages[0], CurrentStageOf(ticketId));
    }

    [Fact]
    public async Task Advance_ThePipelineChangedSoTheNextStageIsNotWhatTheEmailSaid_NoLongerWorks()
    {
        var (service, _, _, ticketId, token, stages) = await ManagerWithLink();
        using (var context = OpenTenantContext())
        {
            // "Screening" was put on hold: the very next stage is no longer an ordinary one.
            context.PipelineStage.Single(x => x.Id == stages[1]).Kind = StageKindConstants.OnHold;
            context.SaveChanges();
        }

        Assert.Equal(StaffActionStateConstants.NoLongerValid, (await service.Execute(Do(token, StaffActionDecisionConstants.Advance))).State);
        Assert.Equal(stages[0], CurrentStageOf(ticketId));
    }

    [Fact]
    public async Task Advance_AWorkflowRuleThatWouldRefuseTheMoveInTheApp_RefusesItHereToo()
    {
        var (service, _, _, ticketId, token, stages) = await ManagerWithLink();
        var workflow = GetWorkflowService();
        var pipelineId = OpenTenantContext().Pipeline.Single(x => x.IsDefault).Id;
        var transition = await workflow.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "needs a recruiter" });
        await workflow.AddRule(transition.Id, new CreateTransitionRuleModel
        {
            RuleKind = RuleKindConstants.ActorHasJobRole,
            Phase = RulePhaseConstants.Validator,
            Ordinal = 0,
            Config = new TransitionRuleConfigModel { JobRole = JobRoleConstants.Recruiter },
        });

        Assert.Equal(StaffActionStateConstants.NoLongerValid, (await service.Resolve(Resolve(token))).State);
        Assert.Equal(StaffActionStateConstants.NoLongerValid, (await service.Execute(Do(token, StaffActionDecisionConstants.Advance))).State);
        Assert.Equal(stages[0], CurrentStageOf(ticketId));
    }

    [Fact]
    public async Task Advance_ExpiredLink_DoesNothing()
    {
        var (service, _, _, ticketId, token, stages) = await ManagerWithLink();
        ChangeToken(token, x => x.ExpiresAt = DateTime.UtcNow.AddHours(-1));

        Assert.Equal(StaffActionStateConstants.Expired, (await service.Execute(Do(token, StaffActionDecisionConstants.Advance))).State);
        Assert.Equal(stages[0], CurrentStageOf(ticketId));
    }

    [Fact]
    public async Task Advance_ALinkWithoutAStageOrTarget_IsNeverValid()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var manager = NewUser(PermissionConstants.ViewCandidates);
        Ctx.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, JobRole = JobRoleConstants.HiringManager, UserId = manager });
        Ctx.SaveChanges();
        var service = BuildTokens();
        var token = await service.Issue(StaffActionPurposeConstants.TicketAdvance, manager, ticketId);

        Assert.Equal(StaffActionStateConstants.NoLongerValid, (await service.Execute(Do(token, StaffActionDecisionConstants.Advance))).State);
    }
}
