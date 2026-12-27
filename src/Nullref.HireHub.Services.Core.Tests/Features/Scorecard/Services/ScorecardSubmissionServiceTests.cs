using Nullref.HireHub.Services.Core.Features.Scorecard.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Scorecard.Services;

/// <summary>TIER0-CHUNK11-SPEC.md §0 Decisions 6/7/8 — the participant-only Create/Update/Submit
/// flow and the Decision 6 visibility gate, the single most important behavioural rule in this
/// chunk.</summary>
public class ScorecardSubmissionServiceTests : TestBase
{
    private (Guid AttributeId1, Guid AttributeId2, Guid PanelId, Guid KitId) SeedFixture()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();

        var ticketService = GetTicketService();
        var ticket = ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidate.Id, JobId = job.Id }).GetAwaiter().GetResult();

        var scorecardService = GetService<ScorecardService>();
        var scorecard = scorecardService.Create(job.Id, new SaveScorecardModel { Name = "Scorecard" }).GetAwaiter().GetResult();
        var category = scorecardService.AddCategory(scorecard.Id, new SaveScorecardCategoryModel { Name = "Category", DisplayOrder = 0 }).GetAwaiter().GetResult();
        var attribute1 = scorecardService.AddAttribute(category.Id, new SaveScorecardAttributeModel { Name = "Attribute 1", DisplayOrder = 0 }).GetAwaiter().GetResult();
        var attribute2 = scorecardService.AddAttribute(category.Id, new SaveScorecardAttributeModel { Name = "Attribute 2", DisplayOrder = 1 }).GetAwaiter().GetResult();

        var panel = new TenantEntity.InterviewPanel
        {
            TicketId = ticket.Id,
            ScheduledStart = DateTime.UtcNow.AddDays(1),
            ScheduledEnd = DateTime.UtcNow.AddDays(1).AddHours(1),
        };
        context.InterviewPanel.Add(panel);
        context.SaveChanges();

        var kitService = GetService<InterviewKitService>();
        var kit = kitService.Create(panel.Id, new SaveInterviewKitModel { FocusAttributeIds = [attribute1.Id, attribute2.Id] }).GetAwaiter().GetResult();

        return (attribute1.Id, attribute2.Id, panel.Id, kit.Id);
    }

    private Guid AddParticipant(Guid panelId)
    {
        var userId = Guid.NewGuid();
        using var context = OpenTenantContext();
        context.InterviewPanelParticipant.Add(new TenantEntity.InterviewPanelParticipant { InterviewPanelId = panelId, UserId = userId });
        context.SaveChanges();
        return userId;
    }

    private ScorecardSubmissionService BuildService() => GetService<ScorecardSubmissionService>(GetJobAuthorizationService());

    [Fact]
    public async Task CreateOrUpdateMine_RejectsANonParticipant()
    {
        var (attributeId1, _, panelId, kitId) = SeedFixture();
        var stranger = Guid.NewGuid();
        SignInAs(stranger);
        var service = BuildService();

        await Assert.ThrowsAsync<CodedForbiddenException>(() => service.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributeId1, Rating = ScorecardRatingConstants.Yes }],
        }));
        _ = panelId;
    }

    [Fact]
    public async Task CreateOrUpdateMine_RejectsARatingForAnAttributeNotOnTheKit()
    {
        var (_, _, panelId, kitId) = SeedFixture();
        var userId = AddParticipant(panelId);
        SignInAs(userId);
        var service = BuildService();

        var foreignAttributeId = Guid.NewGuid();

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = foreignAttributeId, Rating = ScorecardRatingConstants.Yes }],
        }));
    }

    [Fact]
    public async Task CreateOrUpdateMine_AcceptsARatingForANonFocusAttributeOnTheJobsScorecard()
    {
        var (_, _, panelId, kitId) = SeedFixture();
        var userId = AddParticipant(panelId);
        SignInAs(userId);

        Guid otherAttributeId;
        using (var context = OpenTenantContext())
        {
            var categoryId = context.ScorecardCategory.Single().Id;
            var other = await GetService<ScorecardService>().AddAttribute(categoryId, new SaveScorecardAttributeModel { Name = "Not a focus attribute", DisplayOrder = 2 });
            otherAttributeId = other.Id;
        }

        var submission = await BuildService().CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = otherAttributeId, Rating = ScorecardRatingConstants.Yes }],
        });

        Assert.Single(submission.Ratings);
    }

    [Fact]
    public async Task CreateOrUpdateMine_SucceedsForAParticipant_AsDraft()
    {
        var (attributeId1, _, panelId, kitId) = SeedFixture();
        var userId = AddParticipant(panelId);
        SignInAs(userId);
        var service = BuildService();

        var submission = await service.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            GeneralNotes = "Looks strong",
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributeId1, Rating = ScorecardRatingConstants.Yes }],
        });

        Assert.Equal(ScorecardSubmissionStatusConstants.Draft, submission.Status);
        Assert.Equal(userId, submission.InterviewerUserId);
        Assert.Single(submission.Ratings);
    }

    [Fact]
    public async Task CreateOrUpdateMine_RejectsWhenTheExistingSubmissionIsAlreadySubmitted()
    {
        var (attributeId1, _, panelId, kitId) = SeedFixture();
        var userId = AddParticipant(panelId);
        SignInAs(userId);
        var service = BuildService();

        await service.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            OverallRecommendation = ScorecardRatingConstants.Yes,
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributeId1, Rating = ScorecardRatingConstants.Yes }],
        });
        await service.SubmitMine(kitId);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel { GeneralNotes = "edit attempt" }));
    }

    [Fact]
    public async Task SubmitMine_RejectsWhenOverallRecommendationIsStillNull()
    {
        var (attributeId1, _, panelId, kitId) = SeedFixture();
        var userId = AddParticipant(panelId);
        SignInAs(userId);
        var service = BuildService();

        await service.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributeId1, Rating = ScorecardRatingConstants.Yes }],
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitMine(kitId));
    }

    [Fact]
    public async Task SubmitMine_SetsStatusSubmittedAndSubmittedAt()
    {
        var (attributeId1, _, panelId, kitId) = SeedFixture();
        var userId = AddParticipant(panelId);
        SignInAs(userId);
        var service = BuildService();

        await service.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            OverallRecommendation = ScorecardRatingConstants.StrongYes,
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributeId1, Rating = ScorecardRatingConstants.StrongYes }],
        });

        var submitted = await service.SubmitMine(kitId);

        Assert.Equal(ScorecardSubmissionStatusConstants.Submitted, submitted.Status);
        Assert.NotNull(submitted.SubmittedAt);
    }

    [Fact]
    public async Task SubmitMine_RejectsADoubleSubmit()
    {
        var (attributeId1, _, panelId, kitId) = SeedFixture();
        var userId = AddParticipant(panelId);
        SignInAs(userId);
        var service = BuildService();

        await service.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            OverallRecommendation = ScorecardRatingConstants.Yes,
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributeId1, Rating = ScorecardRatingConstants.Yes }],
        });
        await service.SubmitMine(kitId);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitMine(kitId));
    }

    // --- Decision 6 visibility gate ---

    [Fact]
    public async Task List_OwnDraftIsVisibleOnlyToSelf()
    {
        var (attributeId1, _, panelId, kitId) = SeedFixture();
        var self = AddParticipant(panelId);
        SignInAs(self);
        var service = BuildService();

        await service.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributeId1, Rating = ScorecardRatingConstants.No }],
        });

        var list = (await service.List(kitId)).Items;

        var mine = Assert.Single(list);
        Assert.Equal(self, mine.InterviewerUserId);
        Assert.Equal(ScorecardSubmissionStatusConstants.Draft, mine.Status);
    }

    [Fact]
    public async Task List_OwnSubmittedIsVisibleToSelf()
    {
        var (attributeId1, _, panelId, kitId) = SeedFixture();
        var self = AddParticipant(panelId);
        SignInAs(self);
        var service = BuildService();

        await service.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            OverallRecommendation = ScorecardRatingConstants.Yes,
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributeId1, Rating = ScorecardRatingConstants.Yes }],
        });
        await service.SubmitMine(kitId);

        var list = (await service.List(kitId)).Items;

        var mine = Assert.Single(list);
        Assert.Equal(ScorecardSubmissionStatusConstants.Submitted, mine.Status);
    }

    [Fact]
    public async Task List_AnothersDraftIsInvisibleToANonPrivilegedPeerWhoHasNotSubmittedTheirOwn()
    {
        var (attributeId1, attributeId2, panelId, kitId) = SeedFixture();
        var other = AddParticipant(panelId);
        var peer = AddParticipant(panelId);

        SignInAs(other);
        var otherService = BuildService();
        await otherService.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributeId1, Rating = ScorecardRatingConstants.No }],
        });

        SignInAs(peer);
        var peerService = BuildService();
        await peerService.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributeId2, Rating = ScorecardRatingConstants.Yes }],
        });

        var list = (await peerService.List(kitId)).Items;

        var visible = Assert.Single(list);
        Assert.Equal(peer, visible.InterviewerUserId);
    }

    [Fact]
    public async Task List_AnothersSubmittedIsVisibleOnlyOnceTheCallersOwnIsSubmitted()
    {
        var (attributeId1, attributeId2, panelId, kitId) = SeedFixture();
        var other = AddParticipant(panelId);
        var peer = AddParticipant(panelId);

        SignInAs(other);
        var otherService = BuildService();
        await otherService.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            OverallRecommendation = ScorecardRatingConstants.StrongNo,
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributeId1, Rating = ScorecardRatingConstants.StrongNo }],
        });
        await otherService.SubmitMine(kitId);

        SignInAs(peer);
        var peerService = BuildService();
        await peerService.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            OverallRecommendation = ScorecardRatingConstants.Yes,
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributeId2, Rating = ScorecardRatingConstants.Yes }],
        });

        // Peer's own submission is still Draft -> other's Submitted row stays invisible.
        var beforeOwnSubmit = (await peerService.List(kitId)).Items;
        Assert.Single(beforeOwnSubmit);

        // Once the peer submits their own, both rows become visible.
        await peerService.SubmitMine(kitId);
        var afterOwnSubmit = (await peerService.List(kitId)).Items;
        Assert.Equal(2, afterOwnSubmit.Count);
        Assert.Contains(afterOwnSubmit, x => x.InterviewerUserId == other);
    }

    [Fact]
    public async Task List_ViewScorecardsBypassSeesEveryoneRegardlessOfTheCallersOwnStatus()
    {
        var (attributeId1, _, panelId, kitId) = SeedFixture();
        var participant = AddParticipant(panelId);

        SignInAs(participant);
        var participantService = BuildService();
        await participantService.CreateOrUpdateMine(kitId, new SaveScorecardSubmissionModel
        {
            Ratings = [new ScorecardSubmissionRatingModel { ScorecardAttributeId = attributeId1, Rating = ScorecardRatingConstants.No }],
        });

        // A reviewer who holds ViewScorecards tenant-wide, was never a panel participant, and
        // has no submission of their own on this kit at all.
        SignInAsUserWithPermissions(PermissionConstants.ViewScorecards);
        var reviewerService = BuildService();

        var list = (await reviewerService.List(kitId)).Items;

        var visible = Assert.Single(list);
        Assert.Equal(participant, visible.InterviewerUserId);
        Assert.Equal(ScorecardSubmissionStatusConstants.Draft, visible.Status);
    }
}
