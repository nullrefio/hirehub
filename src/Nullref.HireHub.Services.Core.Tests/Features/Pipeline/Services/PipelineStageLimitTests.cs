using Nullref.HireHub.Services.Core.Features.Pipeline.Models;
using Nullref.HireHub.Services.Core.Features.Pipeline.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Pipeline.Services;

/// <summary>Chunk 52c: a stage's soft ticket limits. Each is 0 or more, and Min is at most Max when both are set; either may be null.</summary>
public class PipelineStageLimitTests : TestBase
{
    private PipelineService Service() => GetService<PipelineService>();

    private async Task<(Guid PipelineId, Guid StageId)> SeedPipelineWithAStage()
    {
        var pipeline = await Service().Create(new CreatePipelineModel { Name = $"p-{Guid.NewGuid():N}" });
        var stage = await Service().AddStage(pipeline.Id, new CreatePipelineStageModel { Name = "Interview", Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied });
        return (pipeline.Id, stage.Id);
    }

    private static UpdatePipelineStageModel Update(int? min, int? max) => new()
    {
        Name = "Interview", Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied, MinTickets = min, MaxTickets = max,
    };

    [Theory]
    [InlineData(null, null)]
    [InlineData(0, null)]
    [InlineData(null, 0)]
    [InlineData(0, 0)]
    [InlineData(2, 2)]
    [InlineData(1, 3)]
    [InlineData(null, 5)]
    [InlineData(2, null)]
    public async Task UpdateStage_AcceptsAndPersistsValidLimits(int? min, int? max)
    {
        var (pipelineId, stageId) = await SeedPipelineWithAStage();

        var updated = await Service().UpdateStage(stageId, Update(min, max));

        Assert.Equal(min, updated.MinTickets);
        Assert.Equal(max, updated.MaxTickets);
        var stage = (await Service().Get(pipelineId)).Stages.Single(x => x.Id == stageId);
        Assert.Equal(min, stage.MinTickets);
        Assert.Equal(max, stage.MaxTickets);
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(null, -1)]
    [InlineData(-2, -1)]
    [InlineData(4, 3)]
    [InlineData(1, 0)]
    public async Task UpdateStage_RejectsNegativeLimitsAndMinAboveMax(int? min, int? max)
    {
        var (pipelineId, stageId) = await SeedPipelineWithAStage();
        await Service().UpdateStage(stageId, Update(1, 9));

        await Assert.ThrowsAnyAsync<Exception>(() => Service().UpdateStage(stageId, Update(min, max)));

        var stage = (await Service().Get(pipelineId)).Stages.Single(x => x.Id == stageId);
        Assert.Equal(1, stage.MinTickets);
        Assert.Equal(9, stage.MaxTickets);
    }

    [Fact]
    public async Task AddStage_PersistsLimits_AndRejectsMinAboveMax()
    {
        var pipeline = await Service().Create(new CreatePipelineModel { Name = "p" });

        var added = await Service().AddStage(pipeline.Id, new CreatePipelineStageModel
        {
            Name = "Interview", Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied, MinTickets = 1, MaxTickets = 3,
        });
        Assert.Equal(1, added.MinTickets);
        Assert.Equal(3, added.MaxTickets);

        await Assert.ThrowsAnyAsync<Exception>(() => Service().AddStage(pipeline.Id, new CreatePipelineStageModel
        {
            Name = "Bad", Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied, MinTickets = 5, MaxTickets = 2,
        }));
        Assert.Single((await Service().Get(pipeline.Id)).Stages);
    }

    [Fact]
    public void TheModels_ReportAValidationResult_ForBadLimits()
    {
        var bad = new CreatePipelineStageModel { Name = "x", MinTickets = 3, MaxTickets = 2 };
        var results = bad.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(bad)).ToList();

        Assert.Contains(results, r => r.MemberNames.Contains(nameof(CreatePipelineStageModel.MinTickets)));
        Assert.Empty(new UpdatePipelineStageModel { Name = "x", MinTickets = 2, MaxTickets = 2 }
            .Validate(new System.ComponentModel.DataAnnotations.ValidationContext(new UpdatePipelineStageModel())));
    }
}
