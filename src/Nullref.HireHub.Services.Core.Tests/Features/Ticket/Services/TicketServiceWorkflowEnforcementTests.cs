using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Features.Workflow.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Ticket.Services;

/// <summary>MoveStage enforces the pipeline's workflow: a move no transition allows is refused with a 409
/// (<c>workflow_transition_not_allowed</c>) that names both stages and the allowed targets; BulkMoveStage reports it per ticket.
/// These tests use the enforcing TicketService (<see cref="TestBase.GetEnforcingTicketService"/>); every other test class moves
/// tickets with the permissive one.</summary>
public class TicketServiceWorkflowEnforcementTests : TestBase
{
    private Dictionary<string, Guid> StagesByName(out Guid pipelineId)
    {
        using var context = OpenTenantContext();
        pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var pp = pipelineId;
        return context.PipelineStage.Where(x => x.PipelineId == pp).ToDictionary(x => x.Name, x => x.Id);
    }

    private async Task<Guid> NewTicket(TicketService service, Guid pipelineId, string email)
    {
        Guid candidateId, jobId;
        using (var context = OpenTenantContext())
        {
            var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = email };
            var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
            context.Candidate.Add(candidate);
            context.Job.Add(job);
            context.SaveChanges();
            candidateId = candidate.Id;
            jobId = job.Id;
        }

        var ticket = await service.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });
        return ticket.Id;
    }

    [Fact]
    public async Task MoveStage_AnAllowedMove_Succeeds()
    {
        var stages = StagesByName(out var pipelineId);
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var service = GetEnforcingTicketService();
        var ticketId = await NewTicket(service, pipelineId, "a@example.com");

        var moved = await service.MoveStage(ticketId, new MoveTicketStageModel { StageId = stages["Screening"] });

        Assert.Equal(stages["Screening"], moved.CurrentStageId);
    }

    [Fact]
    public async Task MoveStage_ADisallowedMove_IsRefusedWithAConflictNamingBothStagesAndTheAllowedTargets()
    {
        var stages = StagesByName(out var pipelineId);
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var service = GetEnforcingTicketService();
        var ticketId = await NewTicket(service, pipelineId, "b@example.com");

        var ex = await Assert.ThrowsAsync<ConflictException>(() => service.MoveStage(ticketId, new MoveTicketStageModel { StageId = stages["Offer"] }));

        Assert.Equal(TransitionRuleEvaluationService.WorkflowTransitionNotAllowedCode, ex.Code);
        Assert.Contains("'New'", ex.Message);
        Assert.Contains("'Offer'", ex.Message);
        Assert.Contains("Screening", ex.Message);
        var allowed = Assert.IsType<List<Guid>>(ex.Extensions!["allowedStageIds"]);
        Assert.Contains(stages["Screening"], allowed);
        Assert.DoesNotContain(stages["Offer"], allowed);
        Assert.Equal(stages["New"], ex.Extensions["fromStageId"]);
        Assert.Equal(stages["Offer"], ex.Extensions["toStageId"]);
    }

    [Fact]
    public async Task MoveStage_ARefusedMove_LeavesTheTicketWhereItWas()
    {
        var stages = StagesByName(out var pipelineId);
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var service = GetEnforcingTicketService();
        var ticketId = await NewTicket(service, pipelineId, "c@example.com");

        await Assert.ThrowsAsync<ConflictException>(() => service.MoveStage(ticketId, new MoveTicketStageModel { StageId = stages["Hired"] }));

        Assert.Equal(stages["New"], (await service.Get(ticketId)).CurrentStageId);
    }

    [Fact]
    public async Task MoveStage_HiringIsOnlyPossibleFromTheOfferStage()
    {
        var stages = StagesByName(out var pipelineId);
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var service = GetEnforcingTicketService();
        var ticketId = await NewTicket(service, pipelineId, "d@example.com");
        await service.MoveStage(ticketId, new MoveTicketStageModel { StageId = stages["Interview"] });

        await Assert.ThrowsAsync<ConflictException>(() => service.MoveStage(ticketId, new MoveTicketStageModel { StageId = stages["Hired"] }));
        await service.MoveStage(ticketId, new MoveTicketStageModel { StageId = stages["Offer"] });
        var hired = await service.MoveStage(ticketId, new MoveTicketStageModel { StageId = stages["Hired"] });

        Assert.Equal(stages["Hired"], hired.CurrentStageId);
    }

    [Fact]
    public async Task MoveStage_AHiredTicketCannotBeMovedAnywhere()
    {
        var stages = StagesByName(out var pipelineId);
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var service = GetEnforcingTicketService();
        var ticketId = await NewTicket(service, pipelineId, "e@example.com");
        await service.MoveStage(ticketId, new MoveTicketStageModel { StageId = stages["Interview"] });
        await service.MoveStage(ticketId, new MoveTicketStageModel { StageId = stages["Offer"] });
        await service.MoveStage(ticketId, new MoveTicketStageModel { StageId = stages["Hired"] });

        await Assert.ThrowsAsync<ConflictException>(() => service.MoveStage(ticketId, new MoveTicketStageModel { StageId = stages["Screening"] }));
    }

    [Fact]
    public async Task MoveStage_APersistedWorkflowRowAllowsAMoveTheDefaultsDoNot()
    {
        var stages = StagesByName(out var pipelineId);
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var service = GetEnforcingTicketService();
        var ticketId = await NewTicket(service, pipelineId, "f@example.com");
        await GetWorkflowService().Create(new Nullref.HireHub.Services.Core.Features.Workflow.Models.CreateStageTransitionModel
        {
            PipelineId = pipelineId,
            FromStageId = stages["New"],
            ToStageId = stages["Offer"],
            Name = "Straight to offer",
        });

        var moved = await service.MoveStage(ticketId, new MoveTicketStageModel { StageId = stages["Offer"] });

        Assert.Equal(stages["Offer"], moved.CurrentStageId);
    }

    [Fact]
    public async Task MoveStage_ADeactivatedRowNoLongerAllowsTheMove()
    {
        var stages = StagesByName(out var pipelineId);
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var service = GetEnforcingTicketService();
        var ticketId = await NewTicket(service, pipelineId, "g@example.com");
        var created = await GetWorkflowService().Create(new Nullref.HireHub.Services.Core.Features.Workflow.Models.CreateStageTransitionModel
        {
            PipelineId = pipelineId,
            FromStageId = stages["New"],
            ToStageId = stages["Screening"],
            Name = "Advance",
        });
        using (var context = OpenTenantContext())
        {
            context.StageTransition.Single(x => x.Id == created.Id).IsActive = false;
            context.SaveChanges();
        }

        await Assert.ThrowsAsync<ConflictException>(() => service.MoveStage(ticketId, new MoveTicketStageModel { StageId = stages["Screening"] }));
    }

    [Fact]
    public async Task BulkMoveStage_ReportsARefusedMovePerTicket_AndStillMovesTheOthers()
    {
        var stages = StagesByName(out var pipelineId);
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var service = GetEnforcingTicketService();
        var atInterview = await NewTicket(service, pipelineId, "h@example.com");
        var atNew = await NewTicket(service, pipelineId, "i@example.com");
        await service.MoveStage(atInterview, new MoveTicketStageModel { StageId = stages["Interview"] });

        var results = (await service.BulkMoveStage(new BulkMoveStageModel { TicketIds = [atInterview, atNew], ToStageId = stages["Offer"] })).Items;

        Assert.True(results.Single(x => x.TicketId == atInterview).Succeeded);
        var refused = results.Single(x => x.TicketId == atNew);
        Assert.False(refused.Succeeded);
        Assert.Contains("does not allow moving", refused.Error);
        Assert.Equal(stages["Offer"], (await service.Get(atInterview)).CurrentStageId);
        Assert.Equal(stages["New"], (await service.Get(atNew)).CurrentStageId);
    }

    [Fact]
    public async Task GetAvailableTransitions_ListsEveryOtherStage_MarkingTheOnesTheWorkflowForbidsUnavailable()
    {
        var stages = StagesByName(out var pipelineId);
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var service = GetEnforcingTicketService();
        var ticketId = await NewTicket(service, pipelineId, "j@example.com");

        var available = (await service.GetAvailableTransitions(ticketId)).Items;

        Assert.Equal(stages.Count - 1, available.Count);
        Assert.True(available.Single(x => x.StageId == stages["Screening"]).IsAvailable);
        Assert.True(available.Single(x => x.StageId == stages["Rejected"]).IsAvailable);
        Assert.False(available.Single(x => x.StageId == stages["Offer"]).IsAvailable);
        Assert.False(available.Single(x => x.StageId == stages["Hired"]).IsAvailable);
    }
}
