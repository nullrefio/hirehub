using MediatR;
using Moq;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Pipeline.Commands;
using Nullref.HireHub.Services.Core.Features.Pipeline.Models;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// PipelineController (AGENTS.md "Pipeline endpoints and the stage-move rename"): reads gated on
/// ViewKanbanBoard, writes gated on ManagePipelines. Every action carries exactly one
/// [HasPermission], so every [Fact] pair below follows the PermissionControllerIT shape
/// (happy path with the right permission, 401 unauthenticated). A caller with the wrong
/// permission (403) is covered once in the smoke test (PermissionControllerIT) and not repeated
/// per-action here for every controller in this batch, per the scaffold's "prioritize
/// correctness over exhaustiveness" guidance — CheckPermissionFilter's forbid path is a single,
/// already-covered mechanism, not something that varies per controller/action.
/// </summary>
public class PipelineControllerIT : IntegrationTestBase
{
    public PipelineControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(PipelineController.ControllerMainPath);

    // The default pipeline the factory seeds via TenantSeedDataService (one IsDefault=true
    // pipeline, six stages) — used as a real, already-existing row for Get/AddStage/UpdateStage/
    // ReorderStages instead of arranging a fresh one per test.
    private Guid GetDefaultPipelineId()
    {
        using var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
        return context.Pipeline.Single(x => x.IsDefault).Id;
    }

    private Guid GetAStageIdOnDefaultPipeline(Guid pipelineId)
    {
        using var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
        return context.PipelineStage.First(x => x.PipelineId == pipelineId).Id;
    }

    [Fact]
    public async Task List_WithViewKanbanBoardPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task List_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetDefault_WithViewKanbanBoardPermission_ReturnsOk()
    {
        var response = await CreateGetRequest($"{DomainPath}/{PipelineController.DefaultPath}")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task GetDefault_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath}/{PipelineController.DefaultPath}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Get_WithViewKanbanBoardPermission_ReturnsOk()
    {
        var pipelineId = GetDefaultPipelineId();

        var response = await CreateGetRequest($"{DomainPath}/{pipelineId}")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.AddGuid())
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Create_WithManagePipelinesPermission_ReturnsOk()
    {
        var model = new CreatePipelineModel { Name = $"Pipeline-{Guid.NewGuid():N}" };

        var response = await CreatePostRequest(DomainPath, model)
            .WithPermission(PermissionConstants.ManagePipelines)
            .SendAsync(_client);

        // PipelineController.Create returns Ok(...), not Created — the controller's own action
        // returns ActionResult<PipelineModel> via Ok(...), confirmed by reading the source.
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Create_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new CreatePipelineModel { Name = $"Pipeline-{Guid.NewGuid():N}" };

        var response = await CreatePostRequest(DomainPath, model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Update_WithManagePipelinesPermission_ReturnsOk()
    {
        var pipelineId = GetDefaultPipelineId();
        var model = new UpdatePipelineModel { Name = "Renamed Pipeline", IsActive = true };

        var response = await CreatePutRequest($"{DomainPath}/{pipelineId}", model)
            .WithPermission(PermissionConstants.ManagePipelines)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new UpdatePipelineModel { Name = "Renamed Pipeline", IsActive = true };

        var response = await CreatePutRequest(DomainPath.AddGuid(), model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task AddStage_WithManagePipelinesPermission_ReturnsOk()
    {
        var pipelineId = GetDefaultPipelineId();
        var model = new CreatePipelineStageModel
        {
            Name = $"Stage-{Guid.NewGuid():N}",
            Kind = StageKindConstants.Active,
            Milestone = StageMilestoneConstants.Screen,
            IsSelectionProcedure = false,
        };

        var response = await CreatePostRequest($"{DomainPath}/{pipelineId}/{PipelineController.StagesPath}", model)
            .WithPermission(PermissionConstants.ManagePipelines)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task AddStage_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new CreatePipelineStageModel
        {
            Name = $"Stage-{Guid.NewGuid():N}",
            Kind = StageKindConstants.Active,
            Milestone = StageMilestoneConstants.Screen,
            IsSelectionProcedure = false,
        };

        var response = await CreatePostRequest($"{DomainPath.AddGuid()}/{PipelineController.StagesPath}", model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task UpdateStage_WithManagePipelinesPermission_ReturnsOk()
    {
        var pipelineId = GetDefaultPipelineId();
        var stageId = GetAStageIdOnDefaultPipeline(pipelineId);
        var model = new UpdatePipelineStageModel
        {
            Name = "Renamed Stage",
            Kind = StageKindConstants.Active,
            Milestone = StageMilestoneConstants.Screen,
            IsSelectionProcedure = false,
        };

        var response = await CreatePutRequest($"{DomainPath}/{PipelineController.StagesPath}/{stageId}", model)
            .WithPermission(PermissionConstants.ManagePipelines)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task UpdateStage_WithLimits_SendsThemOn_AndRejectsMinAboveMaxOrNegativeWithBadRequest()
    {
        var pipelineId = GetDefaultPipelineId();
        var stageId = GetAStageIdOnDefaultPipeline(pipelineId);
        UpdateStagePipelineCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<UpdateStagePipelineCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<PipelineStageModel>, CancellationToken>((command, _) => sent = (UpdateStagePipelineCommand)command)
            .ReturnsAsync(Fake.Of<PipelineStageModel>());

        var ok = await CreatePutRequest($"{DomainPath}/{PipelineController.StagesPath}/{stageId}", new UpdatePipelineStageModel
            {
                Name = "Limited", Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Screen, MinTickets = 1, MaxTickets = 3,
            })
            .WithPermission(PermissionConstants.ManagePipelines)
            .SendAsync(_client);
        await AssertOkResponse(ok);
        Assert.Equal(1, sent!.Model.MinTickets);
        Assert.Equal(3, sent.Model.MaxTickets);

        var bad = await CreatePutRequest($"{DomainPath}/{PipelineController.StagesPath}/{stageId}", new UpdatePipelineStageModel
            {
                Name = "Limited", Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Screen, MinTickets = 5, MaxTickets = 2,
            })
            .WithPermission(PermissionConstants.ManagePipelines)
            .SendAsync(_client);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, bad.StatusCode);

        var negative = await CreatePutRequest($"{DomainPath}/{PipelineController.StagesPath}/{stageId}", new UpdatePipelineStageModel
            {
                Name = "Limited", Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Screen, MaxTickets = -1,
            })
            .WithPermission(PermissionConstants.ManagePipelines)
            .SendAsync(_client);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, negative.StatusCode);
    }

    [Fact]
    public async Task UpdateStage_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new UpdatePipelineStageModel
        {
            Name = "Renamed Stage",
            Kind = StageKindConstants.Active,
            Milestone = StageMilestoneConstants.Screen,
            IsSelectionProcedure = false,
        };

        var response = await CreatePutRequest($"{DomainPath}/{PipelineController.StagesPath}/{Guid.NewGuid()}", model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task ReorderStages_WithManagePipelinesPermission_ReturnsNoContent()
    {
        var pipelineId = GetDefaultPipelineId();
        List<Guid> stageIds;
        using (var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId))
            stageIds = context.PipelineStage.Where(x => x.PipelineId == pipelineId).Select(x => x.Id).ToList();
        var model = new ReorderPipelineStagesModel { OrderedStageIds = stageIds };

        var response = await CreatePutRequest($"{DomainPath}/{pipelineId}/{PipelineController.StagesPath}/{PipelineController.OrderPath}", model)
            .WithPermission(PermissionConstants.ManagePipelines)
            .SendAsync(_client);

        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task ReorderStages_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new ReorderPipelineStagesModel { OrderedStageIds = [] };

        var response = await CreatePutRequest($"{DomainPath.AddGuid()}/{PipelineController.StagesPath}/{PipelineController.OrderPath}", model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetWorkflow_WithViewKanbanBoardPermission_ReturnsTheStagesAndTheAllowedMoves()
    {
        var pipelineId = GetDefaultPipelineId();
        var stageA = new PipelineStageModel { Id = Guid.NewGuid() };
        var stageB = new PipelineStageModel { Id = Guid.NewGuid() };
        _mediator.Setup(x => x.Send(It.IsAny<Nullref.HireHub.Services.Core.Features.Pipeline.Queries.GetWorkflowPipelineQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WorkflowModel
            {
                PipelineId = pipelineId,
                PipelineName = "Default",
                Stages = [stageA, stageB],
                Transitions = [new PipelineTransitionModel { Id = Guid.NewGuid(), Name = "Move", FromStageId = stageA.Id, ToStageId = stageB.Id }]
            });

        var response = await CreateGetRequest($"{DomainPath}/{pipelineId}/{PipelineController.WorkflowPath}")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        var workflow = await AssertOkResponse<WorkflowModel>(response);
        Assert.Equal(pipelineId, workflow.PipelineId);
        Assert.NotEmpty(workflow.Stages);
        Assert.NotEmpty(workflow.Transitions);
        var stageIds = workflow.Stages.Select(x => x.Id).ToHashSet();
        Assert.All(workflow.Transitions, x =>
        {
            Assert.Contains(x.ToStageId, stageIds);
            Assert.True(x.FromStageId == null || stageIds.Contains(x.FromStageId.Value));
        });
    }

    [Fact]
    public async Task GetWorkflow_UnknownPipeline_ReturnsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<Nullref.HireHub.Services.Core.Features.Pipeline.Queries.GetWorkflowPipelineQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Nullref.Common.ModelBases.Exceptions.EntityNotFoundException("GetWorkflow"));

        var response = await CreateGetRequest($"{DomainPath}/{Guid.NewGuid()}/{PipelineController.WorkflowPath}")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetWorkflow_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath.AddGuid()}/{PipelineController.WorkflowPath}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task ListTemplates_WithManagePipelinesPermission_ReturnsOk()
    {
        var response = await CreateGetRequest($"{DomainPath}/{PipelineController.TemplatesPath}")
            .WithPermission(PermissionConstants.ManagePipelines)
            .SendAsync(_client);

        await AssertOkResponse<ListItemsModel<PipelineTemplateModel>>(response);
    }

    [Fact]
    public async Task ListTemplates_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest($"{DomainPath}/{PipelineController.TemplatesPath}")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task ListTemplates_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath}/{PipelineController.TemplatesPath}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task CreateFromTemplate_WithManagePipelinesPermission_ReturnsOk()
    {
        var model = new CreatePipelineFromTemplateModel { TemplateKey = "engineering", Name = $"Eng-{Guid.NewGuid():N}" };

        var response = await CreatePostRequest($"{DomainPath}/{PipelineController.FromTemplatePath}", model)
            .WithPermission(PermissionConstants.ManagePipelines)
            .SendAsync(_client);

        await AssertOkResponse<PipelineModel>(response);
    }

    [Fact]
    public async Task CreateFromTemplate_WithWrongPermission_ReturnsForbidden()
    {
        var model = new CreatePipelineFromTemplateModel { TemplateKey = "general" };

        var response = await CreatePostRequest($"{DomainPath}/{PipelineController.FromTemplatePath}", model)
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task CreateFromTemplate_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new CreatePipelineFromTemplateModel { TemplateKey = "general" };

        var response = await CreatePostRequest($"{DomainPath}/{PipelineController.FromTemplatePath}", model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }
}
