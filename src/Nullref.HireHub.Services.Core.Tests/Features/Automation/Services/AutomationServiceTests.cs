using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Automation.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Automation.Services;

/// <summary>TIER0-CHUNK17-SPEC.md §10 (Session 3) — AutomationService's CRUD: Create/Update/
/// Delete round-tripping Condition (a real multi-clause FilterNode tree survives save+reload),
/// AddAction/UpdateAction persisting Ordinal and round-tripping Config, cascade-delete behavior
/// (both AutomationAction and, per the FK actually configured, AutomationRun -- see Delete's own
/// doc comment), and List/ListRuns filtering. Mirrors WorkflowServiceTests' shape, this feature's
/// closest structural sibling. The permission gate itself (ManageAutomations) is not exercised
/// here -- same "tested at the controller/integration level, not the service level" boundary
/// WorkflowServiceTests draws (no [HasPermission] check exists below the controller).</summary>
public class AutomationServiceTests : TestBase
{
    private Guid SeedJob()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Job.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private Guid SeedStage()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        return context.PipelineStage.Where(x => x.PipelineId == pipelineId).OrderBy(x => x.Ordinal).Select(x => x.Id).First();
    }

    private static FilterNodeModel MultiClauseCondition() => new()
    {
        NodeType = FilterNodeTypeConstants.And,
        Clauses =
        [
            new FilterNodeModel { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.JobId, Operator = FilterOperatorConstants.Equals, Value = Guid.NewGuid().ToString() },
            new FilterNodeModel { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.AssignedToUserId, Operator = FilterOperatorConstants.IsNotNull },
        ],
    };

    [Fact]
    public async Task Create_Get_RoundTripsEveryFieldIncludingAMultiClauseCondition()
    {
        var jobId = SeedJob();
        var stageId = SeedStage();
        var service = GetAutomationService();
        var condition = MultiClauseCondition();

        var created = await service.Create(new CreateAutomationRuleModel
        {
            Name = "Nudge stalled candidates",
            JobId = jobId,
            TriggerKind = AutomationTriggerKindConstants.TicketEnteredStage,
            TriggerStageId = stageId,
            TriggerDays = 5,
            Condition = condition,
            IsActive = true,
        });

        var reloaded = await service.Get(created.Id);

        Assert.Equal("Nudge stalled candidates", reloaded.Name);
        Assert.Equal(jobId, reloaded.JobId);
        Assert.Equal(AutomationTriggerKindConstants.TicketEnteredStage, reloaded.TriggerKind);
        Assert.Equal(stageId, reloaded.TriggerStageId);
        Assert.Equal(5, reloaded.TriggerDays);
        Assert.True(reloaded.IsActive);
        Assert.NotNull(reloaded.Condition);
        Assert.Equal(FilterNodeTypeConstants.And, reloaded.Condition!.NodeType);
        Assert.Equal(2, reloaded.Condition.Clauses?.Count);
        Assert.Contains(reloaded.Condition.Clauses!, x => x.Field == FilterFieldConstants.JobId);
        Assert.Contains(reloaded.Condition.Clauses!, x => x.Field == FilterFieldConstants.AssignedToUserId && x.Operator == FilterOperatorConstants.IsNotNull);
        Assert.Empty(reloaded.Actions);
    }

    [Fact]
    public async Task Create_WithNoCondition_RoundTripsNullCondition()
    {
        var service = GetAutomationService();

        var created = await service.Create(new CreateAutomationRuleModel
        {
            Name = "Unconditional rule",
            TriggerKind = AutomationTriggerKindConstants.CandidateCreated,
        });

        var reloaded = await service.Get(created.Id);

        Assert.Null(reloaded.Condition);
        Assert.Null(reloaded.JobId);
    }

    [Fact]
    public async Task Update_RoundTripsChangedFields()
    {
        var service = GetAutomationService();
        var created = await service.Create(new CreateAutomationRuleModel
        {
            Name = "Original",
            TriggerKind = AutomationTriggerKindConstants.CandidateCreated,
            IsActive = true,
        });

        var newJobId = SeedJob();
        var newCondition = MultiClauseCondition();

        var updated = await service.Update(created.Id, new UpdateAutomationRuleModel
        {
            Name = "Renamed",
            JobId = newJobId,
            TriggerKind = AutomationTriggerKindConstants.TagApplied,
            Condition = newCondition,
            IsActive = false,
        });

        Assert.Equal("Renamed", updated.Name);
        Assert.Equal(newJobId, updated.JobId);
        Assert.Equal(AutomationTriggerKindConstants.TagApplied, updated.TriggerKind);
        Assert.False(updated.IsActive);
        Assert.NotNull(updated.Condition);

        var reloaded = await service.Get(created.Id);
        Assert.Equal("Renamed", reloaded.Name);
        Assert.Equal(AutomationTriggerKindConstants.TagApplied, reloaded.TriggerKind);
    }

    [Fact]
    public async Task Create_WithAnUnknownJobId_ThrowsEntityNotFound()
    {
        var service = GetAutomationService();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.Create(new CreateAutomationRuleModel
        {
            Name = "Bad scope",
            JobId = Guid.NewGuid(),
            TriggerKind = AutomationTriggerKindConstants.CandidateCreated,
        }));
    }

    [Fact]
    public async Task Get_UnknownId_ThrowsEntityNotFound()
    {
        var service = GetAutomationService();
        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.Get(Guid.NewGuid()));
    }

    [Fact]
    public async Task AddAction_UpdateAction_PersistOrdinalAndRoundTripEveryConfigField()
    {
        var service = GetAutomationService();
        var rule = await service.Create(new CreateAutomationRuleModel { Name = "Rule", TriggerKind = AutomationTriggerKindConstants.CandidateCreated });

        var config = new AutomationActionConfigModel
        {
            EmailTemplateId = Guid.NewGuid(),
            CustomFieldId = Guid.NewGuid(),
            Value = "hello",
            TargetStageId = Guid.NewGuid(),
        };

        var action = await service.AddAction(rule.Id, new CreateAutomationActionModel
        {
            ActionKind = AutomationActionKindConstants.SetCustomField,
            Ordinal = 2,
            Config = config,
        });

        var reloaded = await service.Get(rule.Id);
        var reloadedAction = Assert.Single(reloaded.Actions);

        Assert.Equal(action.Id, reloadedAction.Id);
        Assert.Equal(2, reloadedAction.Ordinal);
        Assert.Equal(AutomationActionKindConstants.SetCustomField, reloadedAction.ActionKind);
        Assert.Equal(config.EmailTemplateId, reloadedAction.Config.EmailTemplateId);
        Assert.Equal(config.CustomFieldId, reloadedAction.Config.CustomFieldId);
        Assert.Equal(config.Value, reloadedAction.Config.Value);
        Assert.Equal(config.TargetStageId, reloadedAction.Config.TargetStageId);

        var updated = await service.UpdateAction(action.Id, new UpdateAutomationActionModel
        {
            ActionKind = AutomationActionKindConstants.AddTag,
            Ordinal = 7,
            Config = new AutomationActionConfigModel { Value = "urgent" },
        });

        Assert.Equal(AutomationActionKindConstants.AddTag, updated.ActionKind);
        Assert.Equal(7, updated.Ordinal);
        Assert.Equal("urgent", updated.Config.Value);
    }

    [Fact]
    public async Task AddAction_OnAnUnknownAutomationRule_ThrowsEntityNotFound()
    {
        var service = GetAutomationService();

        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.AddAction(Guid.NewGuid(), new CreateAutomationActionModel
        {
            ActionKind = AutomationActionKindConstants.AddNote,
            Ordinal = 0,
        }));
    }

    [Fact]
    public async Task AddAction_TwiceAndListForRule_PreservesOrdinalOrder()
    {
        var service = GetAutomationService();
        var rule = await service.Create(new CreateAutomationRuleModel { Name = "Ordered rule", TriggerKind = AutomationTriggerKindConstants.CandidateCreated });

        await service.AddAction(rule.Id, new CreateAutomationActionModel { ActionKind = AutomationActionKindConstants.AddNote, Ordinal = 5, Config = new AutomationActionConfigModel { Value = "second" } });
        await service.AddAction(rule.Id, new CreateAutomationActionModel { ActionKind = AutomationActionKindConstants.AddTag, Ordinal = 1, Config = new AutomationActionConfigModel { Value = "first" } });

        var reloaded = await service.Get(rule.Id);

        Assert.Equal(2, reloaded.Actions.Count);
        Assert.Equal("first", reloaded.Actions[0].Config.Value);
        Assert.Equal("second", reloaded.Actions[1].Config.Value);
    }

    [Fact]
    public async Task DeleteAction_RemovesJustThatActionFromTheRule()
    {
        var service = GetAutomationService();
        var rule = await service.Create(new CreateAutomationRuleModel { Name = "Rule", TriggerKind = AutomationTriggerKindConstants.CandidateCreated });
        var first = await service.AddAction(rule.Id, new CreateAutomationActionModel { ActionKind = AutomationActionKindConstants.AddNote, Ordinal = 0 });
        var second = await service.AddAction(rule.Id, new CreateAutomationActionModel { ActionKind = AutomationActionKindConstants.AddTag, Ordinal = 1 });

        await service.DeleteAction(first.Id);

        var reloaded = await service.Get(rule.Id);
        var remaining = Assert.Single(reloaded.Actions);
        Assert.Equal(second.Id, remaining.Id);
    }

    [Fact]
    public async Task Delete_CascadesActionsAndRunHistory()
    {
        // TIER0-CHUNK17-SPEC.md §10's own instruction: confirm cascade behavior against the real
        // FK rather than assume Decision 8's "runs stay for audit" framing. Session 1 configured
        // AutomationRun.AutomationRuleId as Cascade (see AutomationRunConfiguration.cs), so a
        // run genuinely does not survive its own rule's deletion -- this test asserts that real
        // behavior, correcting the audit-retention claim rather than papering over it.
        var service = GetAutomationService();
        var rule = await service.Create(new CreateAutomationRuleModel { Name = "Rule", TriggerKind = AutomationTriggerKindConstants.CandidateCreated });
        await service.AddAction(rule.Id, new CreateAutomationActionModel { ActionKind = AutomationActionKindConstants.AddNote, Ordinal = 0 });

        Guid runId;
        using (var context = OpenTenantContext())
        {
            var run = new TenantEntity.AutomationRun
            {
                AutomationRuleId = rule.Id,
                TriggerKind = AutomationTriggerKindConstants.CandidateCreated,
                TriggeredAt = DateTime.UtcNow,
                ConditionPassed = true,
                ActionResults = [],
            };
            context.AutomationRun.Add(run);
            context.SaveChanges();
            runId = run.Id;
        }

        await service.Delete(rule.Id);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.Get(rule.Id));

        using (var context = OpenTenantContext())
        {
            Assert.Empty(context.AutomationAction.Where(x => x.AutomationRuleId == rule.Id));
            Assert.Empty(context.AutomationRun.Where(x => x.Id == runId));
        }
    }

    [Fact]
    public async Task List_FiltersByJobIdTriggerKindAndIsActive()
    {
        var jobId = SeedJob();
        var service = GetAutomationService();

        var matching = await service.Create(new CreateAutomationRuleModel { Name = "Matching", JobId = jobId, TriggerKind = AutomationTriggerKindConstants.TicketCreated, IsActive = true });
        await service.Create(new CreateAutomationRuleModel { Name = "Different job", TriggerKind = AutomationTriggerKindConstants.TicketCreated, IsActive = true });
        await service.Create(new CreateAutomationRuleModel { Name = "Different kind", JobId = jobId, TriggerKind = AutomationTriggerKindConstants.CandidateCreated, IsActive = true });
        await service.Create(new CreateAutomationRuleModel { Name = "Inactive", JobId = jobId, TriggerKind = AutomationTriggerKindConstants.TicketCreated, IsActive = false });

        var page = await service.List(new AutomationRuleQueryModel { JobId = jobId, TriggerKind = AutomationTriggerKindConstants.TicketCreated, IsActive = true });

        Assert.Equal(matching.Id, Assert.Single(page.Items).Id);
    }

    [Fact]
    public async Task ListRuns_ReturnsOnlyThatRulesRuns_NewestFirst()
    {
        var service = GetAutomationService();
        var rule = await service.Create(new CreateAutomationRuleModel { Name = "Rule", TriggerKind = AutomationTriggerKindConstants.CandidateCreated });
        var otherRule = await service.Create(new CreateAutomationRuleModel { Name = "Other rule", TriggerKind = AutomationTriggerKindConstants.CandidateCreated });

        using (var context = OpenTenantContext())
        {
            context.AutomationRun.Add(new TenantEntity.AutomationRun { AutomationRuleId = rule.Id, TriggerKind = AutomationTriggerKindConstants.CandidateCreated, TriggeredAt = DateTime.UtcNow.AddMinutes(-10), ConditionPassed = true, ActionResults = [] });
            context.AutomationRun.Add(new TenantEntity.AutomationRun { AutomationRuleId = rule.Id, TriggerKind = AutomationTriggerKindConstants.CandidateCreated, TriggeredAt = DateTime.UtcNow, ConditionPassed = false, ActionResults = [], Error = "no match" });
            context.AutomationRun.Add(new TenantEntity.AutomationRun { AutomationRuleId = otherRule.Id, TriggerKind = AutomationTriggerKindConstants.CandidateCreated, TriggeredAt = DateTime.UtcNow, ConditionPassed = true, ActionResults = [] });
            context.SaveChanges();
        }

        var page = await service.ListRuns(rule.Id, new AutomationRunQueryModel());

        Assert.Equal(2, page.Items.Count);
        Assert.All(page.Items, x => Assert.Equal(rule.Id, x.AutomationRuleId));
        Assert.False(page.Items[0].ConditionPassed);
        Assert.True(page.Items[1].ConditionPassed);
    }

    [Fact]
    public async Task ListRuns_OnAnUnknownAutomationRule_ThrowsEntityNotFound()
    {
        var service = GetAutomationService();
        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.ListRuns(Guid.NewGuid(), new AutomationRunQueryModel()));
    }
}
