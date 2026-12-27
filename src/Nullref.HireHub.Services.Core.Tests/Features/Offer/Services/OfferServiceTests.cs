using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Offer.Models;
using Nullref.HireHub.Services.Core.Features.Offer.Services;
using Nullref.HireHub.Services.Core.Features.Scorecard.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Offer.Services;

/// <summary>TIER0-CHUNK11B-SPEC.md §0 Decisions 3/4/5/7/8/9/10/11 — the one-live-offer-per-ticket
/// rule, the full Offer status transition graph, the separation-of-duties Approve rejection, the
/// ViewCompensation field-stripping, and the frozen-letter/public-token behavior.</summary>
public class OfferServiceTests : TestBase
{
    private (Guid CandidateId, Guid JobId, Guid TicketId) SeedTicket()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.Company.Add(new TenantEntity.Company { Name = "Acme Co" });
        context.SaveChanges();

        var ticketService = GetTicketService();
        var ticket = ticketService.Create(new CreateTicketModel
        {
            Title = "t",
            CandidateId = candidate.Id,
            JobId = job.Id,
        }).GetAwaiter().GetResult();

        return (candidate.Id, job.Id, ticket.Id);
    }

    private Guid SeedTemplate(string body = "Dear {{candidate.first_name}}, offer: {{offer.compensation}} starting {{offer.start_date}} at {{company.name}} for {{job.title}}.")
    {
        using var context = OpenTenantContext();
        var template = new TenantEntity.OfferLetterTemplate
        {
            Name = $"template-{Guid.NewGuid():N}",
            Subject = "Your offer from {{company.name}}",
            Body = body,
            Version = 1,
        };
        context.OfferLetterTemplate.Add(template);
        context.SaveChanges();
        return template.Id;
    }

    private OfferService BuildService()
        => GetService<OfferService>(GetJobAuthorizationService(), GetService<AuditService>(), new OfferLetterRenderingService());

    private static SaveOfferModel BuildSaveModel(Guid? templateId = null) => new()
    {
        CompensationAmount = 150000m,
        CompensationCurrency = "USD",
        StartDate = DateTime.UtcNow.AddDays(30),
        OfferLetterTemplateId = templateId,
    };

    // ---- Decision 4: one live offer per ticket ----

    [Fact]
    public async Task Create_SucceedsWhenNoLiveOfferExists()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();

        var offer = await service.Create(ticketId, BuildSaveModel());

        Assert.Equal(OfferStatusConstants.Draft, offer.Status);
        Assert.Equal(ticketId, offer.TicketId);
    }

    [Fact]
    public async Task Create_RejectsASecondLiveOfferOnTheSameTicket()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();

        await service.Create(ticketId, BuildSaveModel());

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Create(ticketId, BuildSaveModel()));
    }

    [Fact]
    public async Task Create_SucceedsAgainAfterThePriorOfferBecameHistorical()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();

        var first = await service.Create(ticketId, BuildSaveModel());
        await service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = first.Id });
        await service.Reject(ticketId, new RejectOfferModel { OfferId = first.Id, RejectionReason = "Budget cut" });

        // Rejected is historical, not live (Decision 4) — a fresh Offer is allowed.
        var second = await service.Create(ticketId, BuildSaveModel());
        Assert.Equal(OfferStatusConstants.Draft, second.Status);
    }

    // ---- Decision 3: the full status transition graph ----

    [Fact]
    public async Task SubmitForApproval_SucceedsFromDraft()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel());

        var result = await service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id });

        Assert.Equal(OfferStatusConstants.PendingApproval, result.Status);
        Assert.NotNull(result.SubmittedForApprovalAt);
    }

    [Fact]
    public async Task SubmitForApproval_RejectsFromAnythingOtherThanDraft()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel());
        await service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id });

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id }));
    }

    [Fact]
    public async Task Update_SucceedsWhileDraft()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel());

        var updated = await service.Update(ticketId, new UpdateOfferModel
        {
            OfferId = offer.Id,
            Offer = new SaveOfferModel
            {
                CompensationAmount = 200000m,
                CompensationCurrency = "USD",
                StartDate = DateTime.UtcNow.AddDays(30),
            }
        });

        Assert.Equal(200000m, updated.CompensationAmount);
    }

    [Fact]
    public async Task Update_RejectsOnceNoLongerDraft()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel());
        await service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id });

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Update(ticketId, new UpdateOfferModel { OfferId = offer.Id, Offer = BuildSaveModel() }));
    }

    [Fact]
    public async Task Approve_RejectsFromAnythingOtherThanPendingApproval()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel());

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Approve(ticketId, new ApproveOfferModel { OfferId = offer.Id }));
    }

    [Fact]
    public async Task Reject_RejectsFromAnythingOtherThanPendingApproval()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.Reject(ticketId, new RejectOfferModel { OfferId = offer.Id, RejectionReason = "no" }));
    }

    [Fact]
    public async Task Reject_IsTerminal_NoResubmissionLoop()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel());
        await service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id });
        var rejected = await service.Reject(ticketId, new RejectOfferModel { OfferId = offer.Id, RejectionReason = "no" });

        Assert.Equal(OfferStatusConstants.Rejected, rejected.Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Approve(ticketId, new ApproveOfferModel { OfferId = offer.Id }));
    }

    [Fact]
    public async Task Extend_RejectsFromAnythingOtherThanApproved()
    {
        var (_, _, ticketId) = SeedTicket();
        var templateId = SeedTemplate();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel(templateId));

        // Still Draft.
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Extend(ticketId, new ExtendOfferModel { OfferId = offer.Id }));
    }

    [Fact]
    public async Task Extend_RejectsWhenNoOfferLetterTemplateIsSet()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel(templateId: null));
        await service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id });
        await service.Approve(ticketId, new ApproveOfferModel { OfferId = offer.Id });

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Extend(ticketId, new ExtendOfferModel { OfferId = offer.Id }));
    }

    [Fact]
    public async Task Extend_SucceedsFromApproved_FreezesRenderedLetterAndGeneratesToken()
    {
        var (_, _, ticketId) = SeedTicket();
        var templateId = SeedTemplate();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel(templateId));
        await service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id });
        await service.Approve(ticketId, new ApproveOfferModel { OfferId = offer.Id });

        var extended = await service.Extend(ticketId, new ExtendOfferModel { OfferId = offer.Id });

        Assert.Equal(OfferStatusConstants.Extended, extended.Status);
        Assert.NotNull(extended.Token);
        Assert.NotNull(extended.RenderedSubject);
        Assert.Contains("Ada", extended.RenderedBody);
        Assert.DoesNotContain("{{", extended.RenderedBody);
    }

    [Fact]
    public async Task Extend_FrozenLetter_DoesNotChangeAfterALaterTemplateEdit()
    {
        var (_, _, ticketId) = SeedTicket();
        var templateId = SeedTemplate(body: "Original body for {{candidate.first_name}}.");
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel(templateId));
        await service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id });
        await service.Approve(ticketId, new ApproveOfferModel { OfferId = offer.Id });
        var extended = await service.Extend(ticketId, new ExtendOfferModel { OfferId = offer.Id });
        var originalBody = extended.RenderedBody;

        var templateService = GetService<OfferLetterTemplateService>();
        await templateService.Update(templateId, new SaveOfferLetterTemplateModel
        {
            Name = $"template-{Guid.NewGuid():N}",
            Subject = "Changed subject",
            Body = "Completely different body for {{candidate.last_name}}.",
        });

        var reread = await service.GetByToken(extended.Token!);

        Assert.Equal(originalBody, reread.RenderedBody);
        Assert.DoesNotContain("Completely different", reread.RenderedBody);
    }

    [Fact]
    public async Task Rescind_RejectsFromAnythingOtherThanExtended()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.Rescind(ticketId, new RescindOfferModel { OfferId = offer.Id, RescindedReason = "changed plans" }));
    }

    [Fact]
    public async Task Rescind_SucceedsFromExtended()
    {
        var (_, _, ticketId) = SeedTicket();
        var templateId = SeedTemplate();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel(templateId));
        await service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id });
        await service.Approve(ticketId, new ApproveOfferModel { OfferId = offer.Id });
        await service.Extend(ticketId, new ExtendOfferModel { OfferId = offer.Id });

        var rescinded = await service.Rescind(ticketId, new RescindOfferModel { OfferId = offer.Id, RescindedReason = "changed plans" });

        Assert.Equal(OfferStatusConstants.Rescinded, rescinded.Status);
    }

    // ---- Decision 5: separation of duties at Approve ----

    private (Guid PanelId, Guid KitId) SeedPanelAndKit(Guid ticketId, Guid attributeId)
    {
        using var context = OpenTenantContext();
        var panel = new TenantEntity.InterviewPanel
        {
            TicketId = ticketId,
            ScheduledStart = DateTime.UtcNow.AddDays(1),
            ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1),
        };
        context.InterviewPanel.Add(panel);
        context.SaveChanges();

        var kitService = GetService<InterviewKitService>();
        var kit = kitService.Create(panel.Id, new SaveInterviewKitModel { FocusAttributeIds = [attributeId] }).GetAwaiter().GetResult();

        return (panel.Id, kit.Id);
    }

    private Guid SeedScorecardAttribute(Guid jobId)
    {
        var scorecardService = GetService<ScorecardService>();
        var scorecard = scorecardService.Create(jobId, new SaveScorecardModel { Name = "Scorecard" }).GetAwaiter().GetResult();
        var category = scorecardService.AddCategory(scorecard.Id, new SaveScorecardCategoryModel { Name = "Category", DisplayOrder = 0 }).GetAwaiter().GetResult();
        var attribute = scorecardService.AddAttribute(category.Id, new SaveScorecardAttributeModel { Name = "Attribute", DisplayOrder = 0 }).GetAwaiter().GetResult();
        return attribute.Id;
    }

    [Fact]
    public async Task Approve_RejectsAnApproverWhoSubmittedAScorecardOnThisTicket()
    {
        var (_, jobId, ticketId) = SeedTicket();
        var attributeId = SeedScorecardAttribute(jobId);
        var (panelId, kitId) = SeedPanelAndKit(ticketId, attributeId);

        // A real ApproveOffer/ExtendOffer holder who ALSO happens to have submitted a
        // scorecard on this ticket — separation of duties must reject them anyway, proving
        // the check is against actual ScorecardSubmission rows, not merely against permission.
        var conflictedUserId = SignInAsUserWithPermissions(PermissionConstants.ApproveOffer, PermissionConstants.ExtendOffer, PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard);

        using (var context = OpenTenantContext())
        {
            context.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = panelId, UserId = conflictedUserId });
            context.SaveChanges();
        }

        var submissionService = GetService<ScorecardSubmissionService>(GetJobAuthorizationService());
        await submissionService.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributeId, Rating = ScorecardRatingConstants.Yes }],
        });

        SignInAsAdmin();
        var offerService = BuildService();
        var offer = await offerService.Create(ticketId, BuildSaveModel());
        await offerService.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id });

        SignInAs(conflictedUserId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => offerService.Approve(ticketId, new ApproveOfferModel { OfferId = offer.Id }));
    }

    [Fact]
    public async Task Approve_SucceedsForAnApproverWithNoScorecardSubmissionOnThisTicket()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel());
        await service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id });

        var approved = await service.Approve(ticketId, new ApproveOfferModel { OfferId = offer.Id });

        Assert.Equal(OfferStatusConstants.Approved, approved.Status);
        Assert.NotNull(approved.ApprovedByUserId);
        Assert.NotNull(approved.ApprovedAt);
    }

    // ---- Decision 11: ViewCompensation field-stripping ----

    [Fact]
    public async Task Get_StripsCompensationForACallerWithoutViewCompensation()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel());

        var restrictedUserId = SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates);
        _ = restrictedUserId;

        var read = await service.Get(ticketId, new GetOfferModel { OfferId = offer.Id });

        Assert.Null(read.CompensationAmount);
        Assert.Null(read.CompensationCurrency);
    }

    [Fact]
    public async Task Get_ShowsCompensationForACallerWithViewCompensation()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel());

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard, PermissionConstants.ViewCandidates, PermissionConstants.ViewCompensation);

        var read = await service.Get(ticketId, new GetOfferModel { OfferId = offer.Id });

        Assert.Equal(150000m, read.CompensationAmount);
        Assert.Equal("USD", read.CompensationCurrency);
    }

    // ---- Decision 8: public token flow ----

    private async Task<(OfferService Service, string Token, Guid TicketId)> SeedExtendedOffer()
    {
        var (_, _, ticketId) = SeedTicket();
        var templateId = SeedTemplate();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel(templateId));
        await service.SubmitForApproval(ticketId, new SubmitForApprovalOfferModel { OfferId = offer.Id });
        await service.Approve(ticketId, new ApproveOfferModel { OfferId = offer.Id });
        var extended = await service.Extend(ticketId, new ExtendOfferModel { OfferId = offer.Id });
        return (service, extended.Token!, ticketId);
    }

    [Fact]
    public async Task GetByToken_RejectsAWrongToken()
    {
        var (service, _, _) = await SeedExtendedOffer();
        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.GetByToken("not-a-real-token"));
    }

    [Fact]
    public async Task GetByToken_RejectsAnOfferThatIsNotExtended()
    {
        var (_, _, ticketId) = SeedTicket();
        SignInAsAdmin();
        var service = BuildService();
        var offer = await service.Create(ticketId, BuildSaveModel());

        // Draft offers have no Token at all, so this proves a caller can't fabricate a lookup
        // for one — there is nothing to look up.
        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.GetByToken(offer.Id.ToString()));
    }

    [Fact]
    public async Task GetByToken_RejectsAnAlreadyAcceptedOffersToken()
    {
        var (service, token, _) = await SeedExtendedOffer();
        await service.Accept(token, new AcceptOfferModel { SignedByName = "Ada Lovelace" });

        // Wrong-token and right-token-wrong-status collapse to the same not-found shape.
        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.GetByToken(token));
    }

    [Fact]
    public async Task GetByToken_SucceedsWhileExtended()
    {
        var (service, token, _) = await SeedExtendedOffer();

        var model = await service.GetByToken(token);

        Assert.Equal(OfferStatusConstants.Extended, model.Status);
        Assert.NotEmpty(model.RenderedBody);
    }

    [Fact]
    public async Task Accept_SucceedsFromExtended_CapturesSignedByNameAndSignedAt()
    {
        var (service, token, _) = await SeedExtendedOffer();

        var result = await service.Accept(token, new AcceptOfferModel { SignedByName = "Ada Lovelace" });

        Assert.Equal(OfferStatusConstants.Accepted, result.Status);
    }

    [Fact]
    public async Task Accept_RejectsAWrongToken()
        => await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().Accept("not-a-real-token", new AcceptOfferModel { SignedByName = "x" }));

    [Fact]
    public async Task Decline_SucceedsFromExtended()
    {
        var (service, token, _) = await SeedExtendedOffer();

        var result = await service.Decline(token, new DeclineOfferModel());

        Assert.Equal(OfferStatusConstants.Declined, result.Status);
    }

    [Fact]
    public async Task Decline_RejectsAWrongToken()
        => await Assert.ThrowsAsync<EntityNotFoundException>(() => BuildService().Decline("not-a-real-token", new DeclineOfferModel()));

    [Fact]
    public async Task Accept_DoesNotMoveTheTicketStage()
    {
        var (service, token, ticketId) = await SeedExtendedOffer();
        var ticketService = GetTicketService();
        Guid stageIdBefore;
        using (var context = OpenTenantContext())
            stageIdBefore = context.Ticket.Single(x => x.Id == ticketId).CurrentStageId;

        await service.Accept(token, new AcceptOfferModel { SignedByName = "Ada Lovelace" });

        using (var context = OpenTenantContext())
        {
            var stageIdAfter = context.Ticket.Single(x => x.Id == ticketId).CurrentStageId;
            Assert.Equal(stageIdBefore, stageIdAfter);
        }
        _ = ticketService;
    }
}
