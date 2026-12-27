using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.Services.Core.Features.Automation.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Features.Workflow.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Automation.Services;

/// <summary>TIER0-CHUNK17-SPEC.md Section 10 -- IAutomationActionExecutionService.Execute: every
/// action kind, the ticket-required skip for SendEmail/SetCustomField/MoveStage on a
/// candidate-only firing, CandidateId resolution for AddNote/AddTag, MoveStage's re-entrancy
/// guard and its own gate-failure handling, and NotifyReferrer's documented stub.</summary>
public class AutomationActionExecutionServiceTests : TestBase
{
    private (Guid PipelineId, List<Guid> StageIds) SeededStages()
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

    private (Guid TicketId, Guid JobId, Guid CandidateId) SeedTicket(Guid pipelineId, Guid stageId)
    {
        using var context = OpenTenantContext();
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
            CurrentStageId = stageId,
            CurrentStageEnteredAt = DateTime.UtcNow,
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();

        return (ticket.Id, job.Id, candidate.Id);
    }

    private Guid SeedCandidateOnly()
    {
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate { FirstName = "Grace", LastName = "Hopper" };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return candidate.Id;
    }

    private void EnableAutomations()
    {
        using var context = OpenTenantContext();
        context.Company.Add(new TenantEntity.Company { Name = "Acme", AutomationsEnabled = true });
        context.SaveChanges();
    }

    private Guid SeedRule(AutomationTriggerKindConstants kind = AutomationTriggerKindConstants.TicketCreated)
    {
        using var context = OpenTenantContext();
        var rule = new TenantEntity.AutomationRule { Name = $"rule-{Guid.NewGuid():N}", TriggerKind = kind, IsActive = true };
        context.AutomationRule.Add(rule);
        context.SaveChanges();
        return rule.Id;
    }

    private void SeedAction(Guid ruleId, AutomationActionKindConstants kind, TenantEntity.AutomationActionConfig config, int ordinal = 0)
    {
        using var context = OpenTenantContext();
        context.AutomationAction.Add(new TenantEntity.AutomationAction
        {
            AutomationRuleId = ruleId,
            ActionKind = kind,
            Config = config,
            Ordinal = ordinal,
        });
        context.SaveChanges();
    }

    private async Task<Guid> CreateTransitionWithActorRoleGate(Guid pipelineId, Guid fromStageId, Guid toStageId)
    {
        var workflowService = GetWorkflowService();
        var transition = await workflowService.Create(new CreateStageTransitionModel
        {
            PipelineId = pipelineId,
            FromStageId = fromStageId,
            ToStageId = toStageId,
            Name = $"t-{Guid.NewGuid():N}",
        });
        // The system sentinel actor (Guid.Empty) never holds a JobRoleActor grant, so this rule
        // always fails for an automation-driven move -- a deterministic way to force MoveStage's
        // rule-evaluation gate to block without depending on any other fixture state.
        await workflowService.AddRule(transition.Id, new CreateTransitionRuleModel
        {
            RuleKind = RuleKindConstants.ActorHasJobRole,
            Phase = RulePhaseConstants.Validator,
            Ordinal = 0,
            Config = new TransitionRuleConfigModel { JobRole = JobRoleConstants.HiringManager },
        });
        return transition.Id;
    }

    [Fact]
    public async Task SendEmail_OnACandidateOnlyFiring_RecordsFailureRatherThanThrowing()
    {
        var ruleId = SeedRule();
        SeedAction(ruleId, AutomationActionKindConstants.SendEmail, new TenantEntity.AutomationActionConfig());
        var candidateId = SeedCandidateOnly();
        var executor = GetAutomationActionExecutionService();

        var results = await executor.Execute(ruleId, ticketId: null, candidateId: candidateId, isAutomationOriginated: false);

        var result = Assert.Single(results);
        Assert.False(result.Succeeded);
        Assert.Equal("No ticket to email.", result.Error);
    }

    [Fact]
    public async Task SetCustomField_OnACandidateOnlyFiring_RecordsFailureRatherThanThrowing()
    {
        var ruleId = SeedRule();
        SeedAction(ruleId, AutomationActionKindConstants.SetCustomField, new TenantEntity.AutomationActionConfig { CustomFieldId = Guid.NewGuid(), Value = "x" });
        var candidateId = SeedCandidateOnly();
        var executor = GetAutomationActionExecutionService();

        var results = await executor.Execute(ruleId, ticketId: null, candidateId: candidateId, isAutomationOriginated: false);

        var result = Assert.Single(results);
        Assert.False(result.Succeeded);
        Assert.Equal("No ticket to set a custom field on.", result.Error);
    }

    [Fact]
    public async Task MoveStage_OnACandidateOnlyFiring_RecordsFailureRatherThanThrowing()
    {
        var (pipelineId, stages) = SeededStages();
        var ruleId = SeedRule();
        SeedAction(ruleId, AutomationActionKindConstants.MoveStage, new TenantEntity.AutomationActionConfig { TargetStageId = stages[1] });
        var candidateId = SeedCandidateOnly();
        var executor = GetAutomationActionExecutionService();

        var results = await executor.Execute(ruleId, ticketId: null, candidateId: candidateId, isAutomationOriginated: false);

        var result = Assert.Single(results);
        Assert.False(result.Succeeded);
        Assert.Equal("No ticket to move.", result.Error);
    }

    [Fact]
    public async Task MoveStage_PassesIsAutomationOriginatedThrough_SoAWatchingRuleDoesNotItselfFire()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);

        var moveRuleId = SeedRule();
        SeedAction(moveRuleId, AutomationActionKindConstants.MoveStage, new TenantEntity.AutomationActionConfig { TargetStageId = stages[1] });

        // A second rule watching the exact stage the MoveStage action above targets -- must NOT
        // fire as a result of that action's own internal Fire call (Section 0 Decision 13).
        Guid watchingRuleId;
        using (var context = OpenTenantContext())
        {
            var watchRule = new TenantEntity.AutomationRule
            {
                Name = "watcher",
                TriggerKind = AutomationTriggerKindConstants.TicketEnteredStage,
                TriggerStageId = stages[1],
                IsActive = true,
            };
            context.AutomationRule.Add(watchRule);
            context.SaveChanges();
            context.AutomationAction.Add(new TenantEntity.AutomationAction
            {
                AutomationRuleId = watchRule.Id,
                ActionKind = AutomationActionKindConstants.AddNote,
                Config = new TenantEntity.AutomationActionConfig { Value = "should never run" },
                Ordinal = 0,
            });
            context.SaveChanges();
            watchingRuleId = watchRule.Id;
        }

        // Wired with GetTicketService() (the REAL, real-automation-trigger-wired TicketService)
        // rather than the shared GetAutomationActionExecutionService() helper's own Noop-wired
        // inner instance, precisely so this test exercises Fire's genuine re-entrancy guard
        // end to end, not a fake that would no-op regardless.
        var services = new ServiceCollection();
        services.AddSingleton<ITicketService>(GetTicketService());
        var provider = services.BuildServiceProvider();
        var executor = GetService<AutomationActionExecutionService>(GetTicketEmailService(), provider);

        var results = await executor.Execute(moveRuleId, ticketId: ticketId, candidateId: null, isAutomationOriginated: false);

        Assert.True(Assert.Single(results).Succeeded);

        using var assertContext = OpenTenantContext();
        Assert.Equal(stages[1], assertContext.Ticket.Single(x => x.Id == ticketId).CurrentStageId);
        Assert.Empty(assertContext.AutomationRun.Where(x => x.AutomationRuleId == watchingRuleId));
    }

    [Fact]
    public async Task MoveStage_ActionFailing_IsCaughtAndDoesNotStopALaterOrdinalAction()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, candidateId) = SeedTicket(pipelineId, stages[0]);
        await CreateTransitionWithActorRoleGate(pipelineId, stages[0], stages[1]);

        var ruleId = SeedRule();
        SeedAction(ruleId, AutomationActionKindConstants.MoveStage, new TenantEntity.AutomationActionConfig { TargetStageId = stages[1] }, ordinal: 0);
        SeedAction(ruleId, AutomationActionKindConstants.AddNote, new TenantEntity.AutomationActionConfig { Value = "still ran" }, ordinal: 1);

        var executor = GetAutomationActionExecutionService();
        var results = await executor.Execute(ruleId, ticketId: ticketId, candidateId: null, isAutomationOriginated: false);

        Assert.Equal(2, results.Count);
        Assert.False(results[0].Succeeded); // blocked by the ActorHasJobRole gate
        Assert.True(results[1].Succeeded); // later-Ordinal action still ran

        using var assertContext = OpenTenantContext();
        Assert.Equal(stages[0], assertContext.Ticket.Single(x => x.Id == ticketId).CurrentStageId); // never moved
        Assert.Single(assertContext.CandidateNote.Where(x => x.CandidateId == candidateId));
    }

    [Fact]
    public async Task AddNote_ResolvesCandidateIdFromATicketScopedFiring_AndFromACandidateOnlyFiring()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, ticketCandidateId) = SeedTicket(pipelineId, stages[0]);
        var candidateOnlyId = SeedCandidateOnly();

        var ticketRuleId = SeedRule();
        SeedAction(ticketRuleId, AutomationActionKindConstants.AddNote, new TenantEntity.AutomationActionConfig { Value = "from ticket" });

        var candidateRuleId = SeedRule(AutomationTriggerKindConstants.CandidateCreated);
        SeedAction(candidateRuleId, AutomationActionKindConstants.AddNote, new TenantEntity.AutomationActionConfig { Value = "from candidate" });

        var executor = GetAutomationActionExecutionService();
        await executor.Execute(ticketRuleId, ticketId: ticketId, candidateId: null, isAutomationOriginated: false);
        await executor.Execute(candidateRuleId, ticketId: null, candidateId: candidateOnlyId, isAutomationOriginated: false);

        using var assertContext = OpenTenantContext();
        Assert.Single(assertContext.CandidateNote.Where(x => x.CandidateId == ticketCandidateId && x.Body == "from ticket"));
        Assert.Single(assertContext.CandidateNote.Where(x => x.CandidateId == candidateOnlyId && x.Body == "from candidate"));
    }

    [Fact]
    public async Task AddTag_ResolvesCandidateIdFromATicketScopedFiring_AndFromACandidateOnlyFiring()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, ticketCandidateId) = SeedTicket(pipelineId, stages[0]);
        var candidateOnlyId = SeedCandidateOnly();

        var ticketRuleId = SeedRule();
        SeedAction(ticketRuleId, AutomationActionKindConstants.AddTag, new TenantEntity.AutomationActionConfig { Value = "from-ticket" });

        var candidateRuleId = SeedRule(AutomationTriggerKindConstants.CandidateCreated);
        SeedAction(candidateRuleId, AutomationActionKindConstants.AddTag, new TenantEntity.AutomationActionConfig { Value = "from-candidate" });

        var executor = GetAutomationActionExecutionService();
        var ticketResults = await executor.Execute(ticketRuleId, ticketId: ticketId, candidateId: null, isAutomationOriginated: false);
        var candidateResults = await executor.Execute(candidateRuleId, ticketId: null, candidateId: candidateOnlyId, isAutomationOriginated: false);

        Assert.True(Assert.Single(ticketResults).Succeeded);
        Assert.True(Assert.Single(candidateResults).Succeeded);

        using var assertContext = OpenTenantContext();
        Assert.Contains("from-ticket", assertContext.Candidate.Single(x => x.Id == ticketCandidateId).Tags);
        Assert.Contains("from-candidate", assertContext.Candidate.Single(x => x.Id == candidateOnlyId).Tags);
    }

    [Fact]
    public async Task NotifyReferrer_IsSelectableAndRoundTrips_AndExecutingItRecordsTheDocumentedStubFailure()
    {
        var ruleId = SeedRule();
        SeedAction(ruleId, AutomationActionKindConstants.NotifyReferrer, new TenantEntity.AutomationActionConfig(), ordinal: 3);

        using (var context = OpenTenantContext())
        {
            var persisted = context.AutomationAction.Single(x => x.AutomationRuleId == ruleId);
            Assert.Equal(AutomationActionKindConstants.NotifyReferrer, persisted.ActionKind);
            Assert.Equal(3, persisted.Ordinal);
        }

        var candidateId = SeedCandidateOnly();
        var executor = GetAutomationActionExecutionService();

        var results = await executor.Execute(ruleId, ticketId: null, candidateId: candidateId, isAutomationOriginated: false);

        var result = Assert.Single(results);
        Assert.Equal(AutomationActionKindConstants.NotifyReferrer, result.ActionKind);
        Assert.False(result.Succeeded); // never a silent success
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }
}
