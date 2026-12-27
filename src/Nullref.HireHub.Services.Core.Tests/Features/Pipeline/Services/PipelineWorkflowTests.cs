using Nullref.HireHub.Services.Core.Features.Pipeline.Models;
using Nullref.HireHub.Services.Core.Features.Pipeline.Services;
using Nullref.HireHub.Services.Core.Features.Pipeline.Utilities;
using Nullref.HireHub.Services.Core.Features.Workflow.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Pipeline.Services;

/// <summary>The pipeline workflow: GetWorkflow, the on-the-fly defaults for a pipeline with no rows, IsMoveAllowed, and the
/// persisted rows PipelineService keeps in step with a pipeline's stages (tenant seed, templates, stage add/update/reorder).</summary>
public class PipelineWorkflowTests : TestBase
{
    private PipelineService Service() => GetService<PipelineService>();

    private Guid DefaultPipelineId()
    {
        using var context = OpenTenantContext();
        return context.Pipeline.Single(x => x.IsDefault).Id;
    }

    private List<TenantEntity.StageTransition> Rows(Guid pipelineId)
    {
        using var context = OpenTenantContext();
        return context.StageTransition.Where(x => x.PipelineId == pipelineId).ToList();
    }

    private static bool HasRow(IEnumerable<TenantEntity.StageTransition> rows, Guid? source, Guid to)
        => rows.Any(x => x.FromStageId == source && x.ToStageId == to);

    private static Guid Id(PipelineModel pipeline, string name) => pipeline.Stages.Single(x => x.Name == name).Id;

    // ---------- provisioning (TestBase clears the seeded rows, so seed a fresh tenant's pipeline to look at them) ----------

    [Fact]
    public async Task TenantSeed_PersistsTheDefaultWorkflowForTheDefaultPipeline()
    {
        var options = new DbContextOptionsBuilder<TenantDataContextType>().UseInMemoryDatabase($"seed-{Guid.NewGuid():N}").Options;
        await using var context = TenantDataContextType.Create(options, Guid.NewGuid());
        await context.Database.EnsureCreatedAsync();
        await new TenantSeedDataService().Seed(context);

        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var stages = context.PipelineStage.Where(x => x.PipelineId == pipelineId).ToList();
        var expected = PipelineTransitionDefaults.Build(stages);
        var rows = context.StageTransition.Where(x => x.PipelineId == pipelineId).ToList();

        Assert.NotEmpty(expected);
        Assert.Equal(expected.Count, rows.Count);
        Assert.All(expected, x => Assert.True(HasRow(rows, x.FromStageId, x.ToStageId)));
        Assert.All(rows, x => Assert.True(x.IsActive));
    }

    // ---------- GetWorkflow ----------

    [Fact]
    public async Task GetWorkflow_ForAPipelineWithNoRows_ReturnsTheDefaultsDerivedOnTheFly()
    {
        var pipelineId = DefaultPipelineId();
        Assert.Empty(Rows(pipelineId));

        var workflow = await Service().GetWorkflow(pipelineId);

        Assert.Equal(pipelineId, workflow.PipelineId);
        Assert.False(string.IsNullOrWhiteSpace(workflow.PipelineName));
        Assert.Equal(6, workflow.Stages.Count);
        Assert.Equal(workflow.Stages.OrderBy(x => x.Ordinal).Select(x => x.Id), workflow.Stages.Select(x => x.Id));
        var expected = PipelineTransitionDefaults.Build(workflow.Stages);
        Assert.Equal(expected.Count, workflow.Transitions.Count);
        Assert.All(workflow.Transitions, x => Assert.NotEqual(Guid.Empty, x.Id));
        Assert.Equal(workflow.Transitions.Count, workflow.Transitions.Select(x => x.Id).Distinct().Count());
    }

    [Fact]
    public async Task GetWorkflow_OnTheFlyIdsAreStableAcrossCalls()
    {
        var pipelineId = DefaultPipelineId();

        var first = await Service().GetWorkflow(pipelineId);
        var second = await Service().GetWorkflow(pipelineId);

        Assert.Equal(first.Transitions.Select(x => x.Id), second.Transitions.Select(x => x.Id));
    }

    [Fact]
    public async Task GetWorkflow_OrdersTransitionsFromAnyFirst_ThenByFromStageThenToStage()
    {
        var workflow = await Service().GetWorkflow(DefaultPipelineId());
        var ordinal = workflow.Stages.ToDictionary(x => x.Id, x => x.Ordinal);

        var keys = workflow.Transitions.Select(x => (From: x.FromStageId == null ? -1 : ordinal[x.FromStageId.Value], To: ordinal[x.ToStageId])).ToList();

        Assert.Equal(keys.OrderBy(x => x.From).ThenBy(x => x.To).ToList(), keys);
        Assert.True(workflow.Transitions.First().FromStageId == null);
    }

    [Fact]
    public async Task GetWorkflow_ForAPipelineWithRows_ReturnsOnlyTheActivePersistedRows()
    {
        var pipeline = await Service().CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "general" });
        var rows = Rows(pipeline.Id);
        var victim = rows.First(x => x.FromStageId != null);
        using (var context = OpenTenantContext())
        {
            context.StageTransition.Single(x => x.Id == victim.Id).IsActive = false;
            context.SaveChanges();
        }

        var workflow = await Service().GetWorkflow(pipeline.Id);

        Assert.Equal(rows.Count - 1, workflow.Transitions.Count);
        Assert.DoesNotContain(workflow.Transitions, x => x.Id == victim.Id);
        Assert.All(workflow.Transitions, x => Assert.Contains(rows, r => r.Id == x.Id));
    }

    [Fact]
    public async Task GetWorkflow_UnknownPipeline_IsNotFound()
    {
        await Assert.ThrowsAnyAsync<Exception>(() => Service().GetWorkflow(Guid.NewGuid()));
    }

    // ---------- resolver / IsMoveAllowed ----------

    [Fact]
    public async Task IsMoveAllowed_OnTheFlyDefaults_AllowAdvanceAndRejectButNotSkippingToOfferOrHired()
    {
        SignInAsAdmin();
        var pipelineId = DefaultPipelineId();
        var workflow = await Service().GetWorkflow(pipelineId);
        var byName = workflow.Stages.ToDictionary(x => x.Name, x => x.Id);
        var evaluator = GetEnforcingTransitionRuleEvaluationService();

        Assert.True(await evaluator.IsMoveAllowed(pipelineId, byName["New"], byName["Screening"]));
        Assert.True(await evaluator.IsMoveAllowed(pipelineId, byName["Interview"], byName["Offer"]));
        Assert.True(await evaluator.IsMoveAllowed(pipelineId, byName["New"], byName["Rejected"]));
        Assert.False(await evaluator.IsMoveAllowed(pipelineId, byName["New"], byName["Offer"]));
        Assert.False(await evaluator.IsMoveAllowed(pipelineId, byName["New"], byName["Hired"]));
        Assert.False(await evaluator.IsMoveAllowed(pipelineId, byName["Interview"], byName["Hired"]));
        Assert.True(await evaluator.IsMoveAllowed(pipelineId, byName["Offer"], byName["Hired"]));
    }

    [Fact]
    public async Task IsMoveAllowed_AnyTransition_AppliesOnlyToActiveKindSourceStages()
    {
        var pipelineId = DefaultPipelineId();
        var workflow = await Service().GetWorkflow(pipelineId);
        var byName = workflow.Stages.ToDictionary(x => x.Name, x => x.Id);
        var evaluator = GetEnforcingTransitionRuleEvaluationService();

        // Reject is "from any Active stage": a Hired ticket (terminal) cannot be rejected, and a Rejected one is not "rejected again".
        Assert.False(await evaluator.IsMoveAllowed(pipelineId, byName["Hired"], byName["Rejected"]));
        Assert.True(await evaluator.IsMoveAllowed(pipelineId, byName["Screening"], byName["Rejected"]));
    }

    [Fact]
    public async Task IsMoveAllowed_HiredIsTerminal_NoMoveLeavesIt()
    {
        var pipelineId = DefaultPipelineId();
        var workflow = await Service().GetWorkflow(pipelineId);
        var hired = workflow.Stages.Single(x => x.Kind == StageKindConstants.Hired).Id;
        var evaluator = GetEnforcingTransitionRuleEvaluationService();

        foreach (var stage in workflow.Stages.Where(x => x.Id != hired))
            Assert.False(await evaluator.IsMoveAllowed(pipelineId, hired, stage.Id));
    }

    [Fact]
    public async Task IsMoveAllowed_ReopenBringsARejectedCandidateBack()
    {
        var pipelineId = DefaultPipelineId();
        var workflow = await Service().GetWorkflow(pipelineId);
        var byName = workflow.Stages.ToDictionary(x => x.Name, x => x.Id);
        var evaluator = GetEnforcingTransitionRuleEvaluationService();

        Assert.True(await evaluator.IsMoveAllowed(pipelineId, byName["Rejected"], byName["New"]));
        Assert.True(await evaluator.IsMoveAllowed(pipelineId, byName["Rejected"], byName["Screening"]));
        Assert.False(await evaluator.IsMoveAllowed(pipelineId, byName["Rejected"], byName["Offer"]));
    }

    [Fact]
    public async Task IsMoveAllowed_AFromStageOutsideThePipeline_IsAllowed()
    {
        var pipelineId = DefaultPipelineId();
        var workflow = await Service().GetWorkflow(pipelineId);

        Assert.True(await GetEnforcingTransitionRuleEvaluationService().IsMoveAllowed(pipelineId, Guid.NewGuid(), workflow.Stages[0].Id));
    }

    [Fact]
    public async Task IsMoveAllowed_OncePersistedRowsExist_OnlyThoseApply_AndInactiveOnesDoNot()
    {
        var pipelineId = DefaultPipelineId();
        var workflow = await Service().GetWorkflow(pipelineId);
        var byName = workflow.Stages.ToDictionary(x => x.Name, x => x.Id);
        using (var context = OpenTenantContext())
        {
            context.StageTransition.Add(new TenantEntity.StageTransition { PipelineId = pipelineId, FromStageId = byName["New"], ToStageId = byName["Offer"], Name = "Special", IsActive = true });
            context.StageTransition.Add(new TenantEntity.StageTransition { PipelineId = pipelineId, FromStageId = byName["New"], ToStageId = byName["Screening"], Name = "Off", IsActive = false });
            context.SaveChanges();
        }

        var evaluator = GetEnforcingTransitionRuleEvaluationService();

        Assert.True(await evaluator.IsMoveAllowed(pipelineId, byName["New"], byName["Offer"]));
        Assert.False(await evaluator.IsMoveAllowed(pipelineId, byName["New"], byName["Screening"]));
        Assert.False(await evaluator.IsMoveAllowed(pipelineId, byName["New"], byName["Rejected"]));
    }

    // ---------- templates ----------

    [Theory]
    [InlineData("general")]
    [InlineData("healthcare")]
    [InlineData("hourly")]
    [InlineData("engineering")]
    public async Task CreateFromTemplate_PersistsTheDefaultWorkflow(string key)
    {
        var pipeline = await Service().CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = key });

        var expected = PipelineTransitionDefaults.Build(pipeline.Stages);
        var rows = Rows(pipeline.Id);

        Assert.NotEmpty(expected);
        Assert.Equal(expected.Count, rows.Count);
        Assert.All(expected, x => Assert.True(HasRow(rows, x.FromStageId, x.ToStageId)));
        Assert.Contains(rows, x => x.Name == PipelineTransitionDefaults.AcceptOffer);
    }

    // ---------- stage edits ----------

    [Fact]
    public async Task AddStage_ToAnEmptyPipeline_MaterialisesRowsAsStagesArrive()
    {
        var service = Service();
        var pipeline = await service.Create(new CreatePipelineModel { Name = $"p-{Guid.NewGuid():N}" });
        await service.AddStage(pipeline.Id, new CreatePipelineStageModel { Name = "Applied", Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied });
        await service.AddStage(pipeline.Id, new CreatePipelineStageModel { Name = "Screen", Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Screen });
        await service.AddStage(pipeline.Id, new CreatePipelineStageModel { Name = "Rejected", Kind = StageKindConstants.Rejected, Milestone = StageMilestoneConstants.Archived });

        var stages = (await service.Get(pipeline.Id)).Stages;
        var expected = PipelineTransitionDefaults.Build(stages);
        var rows = Rows(pipeline.Id);

        Assert.Equal(expected.Count, rows.Count);
        Assert.All(expected, x => Assert.True(HasRow(rows, x.FromStageId, x.ToStageId)));
    }

    [Fact]
    public async Task AddStage_ADefaultRowTheTenantRenamedKeepsItsName_AndADeletedOneStaysDeleted()
    {
        var service = Service();
        var pipeline = await service.CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "general" });
        var rows = Rows(pipeline.Id);
        var advance = rows.First(x => x.Name == PipelineTransitionDefaults.Advance);
        var sendBack = rows.First(x => x.Name == PipelineTransitionDefaults.SendBack);
        using (var context = OpenTenantContext())
        {
            context.StageTransition.Single(x => x.Id == advance.Id).Name = "Move along";
            context.StageTransition.Remove(context.StageTransition.Single(x => x.Id == sendBack.Id));
            context.SaveChanges();
        }

        await service.AddStage(pipeline.Id, new CreatePipelineStageModel { Name = "Withdrawn", Kind = StageKindConstants.Withdrawn, Milestone = StageMilestoneConstants.Archived });

        var after = Rows(pipeline.Id);
        Assert.Equal("Move along", after.Single(x => x.Id == advance.Id).Name);
        Assert.False(HasRow(after, sendBack.FromStageId, sendBack.ToStageId));
        var withdrawn = (await service.Get(pipeline.Id)).Stages.Single(x => x.Kind == StageKindConstants.Withdrawn);
        Assert.Contains(after, x => x.FromStageId == null && x.ToStageId == withdrawn.Id && x.Name == PipelineTransitionDefaults.Withdraw);
    }

    [Fact]
    public async Task AddStage_ToALegacyPipelineWithNoRows_PersistsTheWholeDefaultSet()
    {
        var pipelineId = DefaultPipelineId();
        Assert.Empty(Rows(pipelineId));

        await Service().AddStage(pipelineId, new CreatePipelineStageModel { Name = "Withdrawn", Kind = StageKindConstants.Withdrawn, Milestone = StageMilestoneConstants.Archived });

        var stages = (await Service().Get(pipelineId)).Stages;
        var expected = PipelineTransitionDefaults.Build(stages);
        var rows = Rows(pipelineId);
        Assert.Equal(expected.Count, rows.Count);
    }

    [Fact]
    public async Task UpdateStage_ChangingAKind_RederivesTheDefaults()
    {
        var service = Service();
        var pipeline = await service.CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "general" });
        var interview = pipeline.Stages.Single(x => x.Name == "Interview");

        await service.UpdateStage(interview.Id, new UpdatePipelineStageModel
        {
            Name = "Interview", Kind = StageKindConstants.OnHold, Milestone = StageMilestoneConstants.Interview,
        });

        var stages = (await service.Get(pipeline.Id)).Stages;
        var expected = PipelineTransitionDefaults.Build(stages);
        var rows = Rows(pipeline.Id);
        Assert.Contains(rows, x => x.FromStageId == null && x.ToStageId == interview.Id && x.Name == PipelineTransitionDefaults.PutOnHold);
        Assert.All(expected, x => Assert.True(HasRow(rows, x.FromStageId, x.ToStageId)));
    }

    [Fact]
    public async Task UpdateStage_ARowCarryingRulesIsNotRemovedWhenItsDefaultDisappears()
    {
        var service = Service();
        var pipeline = await service.CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "general" });
        var rows = Rows(pipeline.Id);
        var advance = rows.First(x => x.Name == PipelineTransitionDefaults.Advance);
        await GetWorkflowService().AddRule(advance.Id, new CreateTransitionRuleModel { RuleKind = RuleKindConstants.HasAttachment, Phase = RulePhaseConstants.Validator, Ordinal = 0 });

        // Turn the target of that Advance into an On-hold stage: the Advance pair no longer exists as a default.
        await service.UpdateStage(advance.ToStageId, new UpdatePipelineStageModel
        {
            Name = "Parked", Kind = StageKindConstants.OnHold, Milestone = StageMilestoneConstants.Applied,
        });

        Assert.Contains(Rows(pipeline.Id), x => x.Id == advance.Id);
    }

    [Fact]
    public async Task ReorderStages_RederivesAdvanceAndSendBackForTheNewOrder()
    {
        var service = Service();
        var pipeline = await service.CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "general" });
        var order = pipeline.Stages.OrderBy(x => x.Ordinal).Select(x => x.Id).ToList();
        // Swap Screen and Interview (positions 1 and 2).
        (order[1], order[2]) = (order[2], order[1]);

        await service.ReorderStages(pipeline.Id, new ReorderPipelineStagesModel { OrderedStageIds = order });

        var stages = (await service.Get(pipeline.Id)).Stages;
        var expected = PipelineTransitionDefaults.Build(stages);
        var rows = Rows(pipeline.Id);
        Assert.All(expected, x => Assert.True(HasRow(rows, x.FromStageId, x.ToStageId)));
        Assert.Contains(rows, x => x.FromStageId == order[0] && x.ToStageId == order[1] && x.Name == PipelineTransitionDefaults.Advance);
    }

    // ---------- WorkflowService on a legacy pipeline ----------

    [Fact]
    public async Task WorkflowCreate_OnAPipelineWithNoRows_KeepsTheDefaultsAndAddsTheNewTransition()
    {
        var pipelineId = DefaultPipelineId();
        var workflow = await Service().GetWorkflow(pipelineId);
        var byName = workflow.Stages.ToDictionary(x => x.Name, x => x.Id);
        var defaults = PipelineTransitionDefaults.Build(workflow.Stages);

        // A pair the defaults do not contain (New straight to Offer).
        var created = await GetWorkflowService().Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = byName["New"], ToStageId = byName["Offer"], Name = "Straight to offer" });

        var rows = Rows(pipelineId);
        Assert.Equal(defaults.Count + 1, rows.Count);
        Assert.Contains(rows, x => x.Id == created.Id);
        Assert.True(await GetEnforcingTransitionRuleEvaluationService().IsMoveAllowed(pipelineId, byName["New"], byName["Screening"]));
    }

    [Fact]
    public async Task WorkflowCreate_OnADefaultPair_AdoptsTheDefaultRowInsteadOfConflicting()
    {
        var pipelineId = DefaultPipelineId();
        var workflow = await Service().GetWorkflow(pipelineId);
        var byName = workflow.Stages.ToDictionary(x => x.Name, x => x.Id);

        var created = await GetWorkflowService().Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = byName["New"], ToStageId = byName["Screening"], Name = "Renamed advance" });

        var rows = Rows(pipelineId);
        Assert.Equal("Renamed advance", rows.Single(x => x.Id == created.Id).Name);
        Assert.Single(rows, x => x.FromStageId == byName["New"] && x.ToStageId == byName["Screening"]);
    }

    // ---------- the CreateAssignment effect (Chunk 54a) ----------

    private List<TenantEntity.TransitionEffect> EffectsOf(IEnumerable<Guid> transitionIds)
    {
        var ids = transitionIds.ToList();
        using var context = OpenTenantContext();
        return context.TransitionEffect.Where(x => ids.Contains(x.StageTransitionId)).ToList();
    }

    [Fact]
    public async Task CreateFromTemplate_PutsOneCreateAssignmentEffectOnEveryMoveIntoAHiredStage_AndOnNoOther()
    {
        var pipeline = await Service().CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "general" });
        var hired = pipeline.Stages.Where(x => x.Kind == StageKindConstants.Hired).Select(x => x.Id).ToHashSet();
        var rows = Rows(pipeline.Id);

        var intoHired = rows.Where(x => hired.Contains(x.ToStageId)).ToList();
        Assert.NotEmpty(intoHired);
        foreach (var row in intoHired)
            Assert.Equal(EffectKindConstants.CreateAssignment, Assert.Single(EffectsOf([row.Id])).EffectKind);
        Assert.Empty(EffectsOf(rows.Where(x => !hired.Contains(x.ToStageId)).Select(x => x.Id)));
    }

    [Fact]
    public async Task UpdateStage_WhenTheHiredStageStopsBeingHired_TheDefaultRowsIntoItGoWithTheirEffects_AndNothingIsOrphaned()
    {
        var service = Service();
        var pipeline = await service.CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "general" });
        var hired = pipeline.Stages.Single(x => x.Kind == StageKindConstants.Hired);
        var before = Rows(pipeline.Id).Where(x => x.ToStageId == hired.Id).Select(x => x.Id).ToList();
        Assert.NotEmpty(before);

        await service.UpdateStage(hired.Id, new UpdatePipelineStageModel { Name = hired.Name, Kind = StageKindConstants.OnHold, Milestone = StageMilestoneConstants.Applied });

        var rows = Rows(pipeline.Id);
        Assert.DoesNotContain(rows, x => before.Contains(x.Id));
        Assert.Empty(EffectsOf(before));
        using var context = OpenTenantContext();
        var live = context.StageTransition.Select(x => x.Id).ToHashSet();
        Assert.All(context.TransitionEffect.ToList(), e => Assert.Contains(e.StageTransitionId, live));
    }

    [Fact]
    public async Task UpdateStage_ARowThatCarriesAnotherEffectIsKept_WhenItsHiredDefaultDisappears()
    {
        var service = Service();
        var pipeline = await service.CreateFromTemplate(new CreatePipelineFromTemplateModel { TemplateKey = "general" });
        var hired = pipeline.Stages.Single(x => x.Kind == StageKindConstants.Hired);
        var row = Rows(pipeline.Id).First(x => x.ToStageId == hired.Id);
        using (var context = OpenTenantContext())
        {
            context.TransitionEffect.Add(new TenantEntity.TransitionEffect
            {
                StageTransitionId = row.Id, EffectKind = EffectKindConstants.SendEmail, Config = new TenantEntity.TransitionEffectConfig(), Ordinal = 1,
            });
            context.SaveChanges();
        }

        await service.UpdateStage(hired.Id, new UpdatePipelineStageModel { Name = hired.Name, Kind = StageKindConstants.OnHold, Milestone = StageMilestoneConstants.Applied });

        Assert.Contains(Rows(pipeline.Id), x => x.Id == row.Id);
        Assert.Contains(EffectsOf([row.Id]), x => x.EffectKind == EffectKindConstants.SendEmail);
    }
}
