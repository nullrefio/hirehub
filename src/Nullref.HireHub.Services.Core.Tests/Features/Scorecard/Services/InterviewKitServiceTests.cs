using Nullref.HireHub.Services.Core.Features.Scorecard.Models;
using Nullref.HireHub.Services.Core.Features.Scorecard.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Scorecard.Services;

/// <summary>TIER0-CHUNK11-SPEC.md §0 Decisions 3/4/5 — InterviewKit's 1:1 tie to an
/// InterviewPanel, the 6-focus-attribute cap, and the coverage-count read.</summary>
public class InterviewKitServiceTests : TestBase
{
    private (Guid JobId, Guid TicketId) SeedTicket()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();

        var ticketService = GetTicketService();
        var ticket = ticketService.Create(new CreateTicketModel
        {
            Title = "t",
            CandidateId = candidate.Id,
            JobId = job.Id,
        }).GetAwaiter().GetResult();

        return (job.Id, ticket.Id);
    }

    private Guid SeedPanel(Guid ticketId)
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
        return panel.Id;
    }

    /// <summary>Creates a Scorecard on <paramref name="jobId"/> with enough categories to hold
    /// <paramref name="attributeCount"/> attributes (spreading across categories once the
    /// 6-per-category cap is hit, since that cap is independent of InterviewKit's own
    /// 6-focus-attribute cap under test here), returning their ids.</summary>
    private async Task<List<Guid>> SeedScorecardWithAttributes(Guid jobId, int attributeCount)
    {
        var scorecardService = GetService<ScorecardService>();
        var scorecard = await scorecardService.Create(jobId, new SaveScorecardModel { Name = "Scorecard" });

        var attributeIds = new List<Guid>();
        var remaining = attributeCount;
        var categoryIndex = 0;
        while (remaining > 0)
        {
            var category = await scorecardService.AddCategory(scorecard.Id, new SaveScorecardCategoryModel { Name = $"Category {categoryIndex}", DisplayOrder = categoryIndex });
            var countForThisCategory = Math.Min(remaining, ScorecardService.MaxAttributesPerCategory);
            for (var i = 0; i < countForThisCategory; i++)
            {
                var attribute = await scorecardService.AddAttribute(category.Id, new SaveScorecardAttributeModel { Name = $"Attribute {categoryIndex}-{i}", DisplayOrder = i });
                attributeIds.Add(attribute.Id);
            }
            remaining -= countForThisCategory;
            categoryIndex++;
        }

        return attributeIds;
    }

    private InterviewKitService BuildService() => GetService<InterviewKitService>();

    [Fact]
    public async Task Create_RejectsWhenThePanelsJobHasNoScorecardYet()
    {
        var (_, ticketId) = SeedTicket();
        var panelId = SeedPanel(ticketId);
        var service = BuildService();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Create(panelId, new SaveInterviewKitModel { Name = "Kit" }));
    }

    [Fact]
    public async Task Create_SucceedsAndPicksFocusAttributes()
    {
        var (jobId, ticketId) = SeedTicket();
        var panelId = SeedPanel(ticketId);
        var attributeIds = await SeedScorecardWithAttributes(jobId, 3);
        var service = BuildService();

        var kit = await service.Create(panelId, new SaveInterviewKitModel { Name = "Kit", FocusAttributeIds = attributeIds.Take(2).ToList() });

        Assert.Equal(panelId, kit.InterviewPanelId);
        Assert.Equal(2, kit.FocusAttributeIds.Count);
    }

    [Fact]
    public async Task Create_RejectsASecondKitForTheSamePanel()
    {
        var (jobId, ticketId) = SeedTicket();
        var panelId = SeedPanel(ticketId);
        await SeedScorecardWithAttributes(jobId, 1);
        var service = BuildService();

        await service.Create(panelId, new SaveInterviewKitModel { Name = "Kit" });

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.Create(panelId, new SaveInterviewKitModel { Name = "Second Kit" }));
    }

    [Fact]
    public async Task Create_RejectsAFocusAttributeNotBelongingToThisJobsScorecard()
    {
        var (jobId, ticketId) = SeedTicket();
        var panelId = SeedPanel(ticketId);
        await SeedScorecardWithAttributes(jobId, 1);
        var service = BuildService();

        var foreignAttributeId = Guid.NewGuid();

        await Assert.ThrowsAsync<ArgumentException>(() => service.Create(panelId, new SaveInterviewKitModel { FocusAttributeIds = [foreignAttributeId] }));
    }

    [Fact]
    public async Task Create_AllowsUpToSixFocusAttributes_RejectsASeventh()
    {
        var (jobId, ticketId) = SeedTicket();
        var panelId = SeedPanel(ticketId);
        var attributeIds = await SeedScorecardWithAttributes(jobId, 7);
        var service = BuildService();

        var sevenIds = attributeIds.Take(7).ToList();

        // The cap violation is caught by SaveInterviewKitModel's own Validate() (no TenantContext
        // needed for a plain count check) and surfaces as RequestValidationException via the
        // .Validate() extension, not as the service's own ArgumentException (that's reserved for
        // membership checks that DO need TenantContext, e.g. an attribute not on this job's
        // Scorecard at all).
        await Assert.ThrowsAsync<Nullref.Common.ModelBases.Exceptions.RequestValidationException>(
            () => service.Create(panelId, new SaveInterviewKitModel { FocusAttributeIds = sevenIds }));

        // Sanity: exactly 6 (the cap) still succeeds.
        var kit = await service.Create(panelId, new SaveInterviewKitModel { FocusAttributeIds = sevenIds.Take(6).ToList() });
        Assert.Equal(6, kit.FocusAttributeIds.Count);
    }

    [Fact]
    public async Task Update_ReplacesFocusAttributesAndCustomQuestionsWholesale()
    {
        var (jobId, ticketId) = SeedTicket();
        var panelId = SeedPanel(ticketId);
        var attributeIds = await SeedScorecardWithAttributes(jobId, 3);
        var service = BuildService();

        await service.Create(panelId, new SaveInterviewKitModel
        {
            FocusAttributeIds = [attributeIds[0]],
            CustomQuestions = [new SaveCustomQuestionModel { Text = "Q1" }],
        });

        var updated = await service.Update(panelId, new SaveInterviewKitModel
        {
            FocusAttributeIds = [attributeIds[1], attributeIds[2]],
            CustomQuestions = [new SaveCustomQuestionModel { Text = "Q2", ScorecardAttributeId = attributeIds[1] }],
        });

        Assert.Equal(2, updated.FocusAttributeIds.Count);
        Assert.DoesNotContain(attributeIds[0], updated.FocusAttributeIds);
        Assert.Single(updated.CustomQuestions);
        Assert.Equal("Q2", updated.CustomQuestions[0].Text);
    }

    [Fact]
    public async Task GetAttributeCoverage_CountsSiblingKitsAcrossOtherPanelsOnTheSameTicket_ExcludingTheKitBeingEdited()
    {
        var (jobId, ticketId) = SeedTicket();
        var attributeIds = await SeedScorecardWithAttributes(jobId, 2);
        var service = BuildService();

        var panelA = SeedPanel(ticketId);
        var panelB = SeedPanel(ticketId);
        var panelC = SeedPanel(ticketId);

        var kitA = await service.Create(panelA, new SaveInterviewKitModel { FocusAttributeIds = [attributeIds[0]] });
        await service.Create(panelB, new SaveInterviewKitModel { FocusAttributeIds = [attributeIds[0], attributeIds[1]] });
        await service.Create(panelC, new SaveInterviewKitModel { FocusAttributeIds = [attributeIds[1]] });

        var coverage = (await service.GetAttributeCoverage(ticketId, new GetAttributeCoverageInterviewKitModel { ExcludeInterviewKitId = kitA.Id })).Items;

        var attr0Coverage = coverage.Single(x => x.ScorecardAttributeId == attributeIds[0]);
        var attr1Coverage = coverage.Single(x => x.ScorecardAttributeId == attributeIds[1]);

        // attributeIds[0]: kitA (excluded) + kitB -> 1 remaining sibling.
        Assert.Equal(1, attr0Coverage.CoverageCount);
        // attributeIds[1]: kitB + kitC -> 2 siblings, kitA never focused on it anyway.
        Assert.Equal(2, attr1Coverage.CoverageCount);
    }

    [Fact]
    public async Task GetAttributeCoverage_ReturnsEmptyWhenTheJobHasNoScorecard()
    {
        var (_, ticketId) = SeedTicket();
        var service = BuildService();

        var coverage = (await service.GetAttributeCoverage(ticketId, new GetAttributeCoverageInterviewKitModel())).Items;

        Assert.Empty(coverage);
    }
}
