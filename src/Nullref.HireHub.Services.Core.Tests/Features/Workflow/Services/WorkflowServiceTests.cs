using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Workflow.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Workflow.Services;

/// <summary>TIER0-CHUNK16-SPEC.md §10 — WorkflowService's two filtered-uniqueness rules
/// (§4's Postgres-NULL-semantics reasoning, re-checked in the service layer) and cascade
/// delete.</summary>
public class WorkflowServiceTests : TestBase
{
    private (Guid PipelineId, List<Guid> StageIds) SeededPipeline()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var stageIds = context.PipelineStage
            .Where(x => x.PipelineId == pipelineId)
            .OrderBy(x => x.Ordinal)
            .Select(x => x.Id)
            .ToList();
        return (pipelineId, stageIds);
    }

    [Fact]
    public async Task Create_RejectsASecondSpecificTransitionForTheSamePipelineFromAndTo()
    {
        var (pipelineId, stages) = SeededPipeline();
        var service = GetWorkflowService();

        await service.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "First" });

        await Assert.ThrowsAsync<ArgumentException>(() => service.Create(new CreateStageTransitionModel
        {
            PipelineId = pipelineId,
            FromStageId = stages[0],
            ToStageId = stages[1],
            Name = "Duplicate",
        }));
    }

    [Fact]
    public async Task Update_RejectsChangingIntoASecondSpecificTransitionForTheSamePipelineFromAndTo()
    {
        var (pipelineId, stages) = SeededPipeline();
        var service = GetWorkflowService();

        await service.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "First" });
        var second = await service.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[2], Name = "Second" });

        await Assert.ThrowsAsync<ArgumentException>(() => service.Update(second.Id, new UpdateStageTransitionModel
        {
            FromStageId = stages[0],
            ToStageId = stages[1],
            Name = "Second",
            IsActive = true,
        }));
    }

    [Fact]
    public async Task Create_RejectsASecondGlobalTransitionForTheSamePipelineAndTo()
    {
        var (pipelineId, stages) = SeededPipeline();
        var service = GetWorkflowService();

        await service.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = null, ToStageId = stages[5], Name = "Global reject" });

        await Assert.ThrowsAsync<ArgumentException>(() => service.Create(new CreateStageTransitionModel
        {
            PipelineId = pipelineId,
            FromStageId = null,
            ToStageId = stages[5],
            Name = "Duplicate global",
        }));
    }

    [Fact]
    public async Task Update_RejectsChangingIntoASecondGlobalTransitionForTheSamePipelineAndTo()
    {
        var (pipelineId, stages) = SeededPipeline();
        var service = GetWorkflowService();

        await service.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = null, ToStageId = stages[5], Name = "Global reject" });
        var second = await service.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = null, ToStageId = stages[4], Name = "Global hire" });

        await Assert.ThrowsAsync<ArgumentException>(() => service.Update(second.Id, new UpdateStageTransitionModel
        {
            FromStageId = null,
            ToStageId = stages[5],
            Name = "Global hire",
            IsActive = true,
        }));
    }

    [Fact]
    public async Task Create_AllowsTwoSpecificTransitionsWithDifferentFromStageToTheSameToStage()
    {
        var (pipelineId, stages) = SeededPipeline();
        var service = GetWorkflowService();

        var first = await service.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[2], Name = "A" });
        var second = await service.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[1], ToStageId = stages[2], Name = "B" });

        Assert.NotEqual(first.Id, second.Id);

        var list = (await service.ListForPipeline(pipelineId)).Items;
        Assert.Contains(list, x => x.Id == first.Id);
        Assert.Contains(list, x => x.Id == second.Id);
    }

    [Fact]
    public async Task Delete_CascadesRulesAndEffects_AndDoesNotTouchTicketStageTransitionHistory()
    {
        var (pipelineId, stages) = SeededPipeline();
        var service = GetWorkflowService();

        Guid ticketId;
        using (var context = OpenTenantContext())
        {
            var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
            var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
            context.Candidate.Add(candidate);
            context.Job.Add(job);
            context.SaveChanges();

            var ticket = new TenantEntity.Ticket
            {
                Title = "t",
                CandidateId = candidate.Id,
                JobId = job.Id,
                CurrentStageId = stages[0],
                PortalToken = Guid.NewGuid().ToString("N"),
            };
            context.Ticket.Add(ticket);
            context.SaveChanges();
            ticketId = ticket.Id;

            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
            {
                TicketId = ticketId,
                FromStageId = null,
                ToStageId = stages[0],
                OccurredAt = DateTime.UtcNow,
                WasSkipped = false,
                IsAutomated = false,
            });
            context.SaveChanges();
        }

        var transition = await service.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "Advance" });
        await service.AddRule(transition.Id, new CreateTransitionRuleModel { RuleKind = RuleKindConstants.HasAttachment, Phase = RulePhaseConstants.Validator, Ordinal = 0 });
        await service.AddEffect(transition.Id, new CreateTransitionEffectModel
        {
            EffectKind = EffectKindConstants.AddNote,
            Ordinal = 0,
            Config = new TransitionEffectConfigModel { Value = "note" },
        });

        await service.Delete(transition.Id);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.Get(transition.Id));

        using (var context = OpenTenantContext())
        {
            Assert.Empty(context.TransitionRule.Where(x => x.StageTransitionId == transition.Id));
            Assert.Empty(context.TransitionEffect.Where(x => x.StageTransitionId == transition.Id));
            Assert.Single(context.TicketStageTransition.Where(x => x.TicketId == ticketId));
        }
    }

    [Fact]
    public async Task AddRule_PersistsOrdinalAndRoundTripsEveryConfigField()
    {
        var (pipelineId, stages) = SeededPipeline();
        var service = GetWorkflowService();

        var transition = await service.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "Advance" });

        var config = new TransitionRuleConfigModel
        {
            JobRole = JobRoleConstants.HiringManager,
            StageId = stages[2],
            CustomFieldId = Guid.NewGuid(),
            Operator = FilterOperatorConstants.GreaterThan,
            Value = "42",
            MinCount = 2,
            Days = 5,
            CompareTo = NotSameActorAsSourceConstants.ScorecardSubmitter,
        };

        var rule = await service.AddRule(transition.Id, new CreateTransitionRuleModel
        {
            RuleKind = RuleKindConstants.CustomFieldMatches,
            Phase = RulePhaseConstants.Validator,
            Ordinal = 3,
            ErrorMessage = "custom message",
            Config = config,
        });

        var reloaded = await service.Get(transition.Id);
        var reloadedRule = Assert.Single(reloaded.Rules);

        Assert.Equal(rule.Id, reloadedRule.Id);
        Assert.Equal(3, reloadedRule.Ordinal);
        Assert.Equal("custom message", reloadedRule.ErrorMessage);
        Assert.Equal(config.JobRole, reloadedRule.Config.JobRole);
        Assert.Equal(config.StageId, reloadedRule.Config.StageId);
        Assert.Equal(config.CustomFieldId, reloadedRule.Config.CustomFieldId);
        Assert.Equal(config.Operator, reloadedRule.Config.Operator);
        Assert.Equal(config.Value, reloadedRule.Config.Value);
        Assert.Equal(config.MinCount, reloadedRule.Config.MinCount);
        Assert.Equal(config.Days, reloadedRule.Config.Days);
        Assert.Equal(config.CompareTo, reloadedRule.Config.CompareTo);
    }

    [Fact]
    public async Task AddEffect_PersistsOrdinalAndRoundTripsEveryConfigField()
    {
        var (pipelineId, stages) = SeededPipeline();
        var service = GetWorkflowService();

        var transition = await service.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "Advance" });

        var config = new TransitionEffectConfigModel
        {
            EmailTemplateId = Guid.NewGuid(),
            CustomFieldId = Guid.NewGuid(),
            Value = "hello",
        };

        var effect = await service.AddEffect(transition.Id, new CreateTransitionEffectModel
        {
            EffectKind = EffectKindConstants.SetCustomField,
            Ordinal = 2,
            Config = config,
        });

        var reloaded = await service.Get(transition.Id);
        var reloadedEffect = Assert.Single(reloaded.Effects);

        Assert.Equal(effect.Id, reloadedEffect.Id);
        Assert.Equal(2, reloadedEffect.Ordinal);
        Assert.Equal(config.EmailTemplateId, reloadedEffect.Config.EmailTemplateId);
        Assert.Equal(config.CustomFieldId, reloadedEffect.Config.CustomFieldId);
        Assert.Equal(config.Value, reloadedEffect.Config.Value);
    }
}
