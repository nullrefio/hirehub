using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Automation.Services;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Automation.Services;

/// <summary>TIER0-CHUNK17-SPEC.md Section 10 -- verifies the four event call sites
/// (TicketService.Create/MoveStage, CandidateService.Create/AddTag) each call
/// IAutomationTriggerService.Fire exactly once with the expected kind/id arguments. Uses a
/// recording spy in place of the real AutomationTriggerService -- the same "verify the call,
/// don't re-test Fire's own logic here" boundary TransitionRuleEvaluationServiceTests already
/// draws around TicketServiceTests for ITransitionRuleEvaluationService.</summary>
public class AutomationCallSiteTests : TestBase
{
    private sealed class SpyAutomationTriggerService : IAutomationTriggerService
    {
        public List<(AutomationTriggerKindConstants Kind, Guid? TicketId, Guid? CandidateId, Guid? StageId, bool IsAutomationOriginated)> Calls { get; } = [];

        public Task Fire(
            AutomationTriggerKindConstants kind,
            Guid? ticketId = null,
            Guid? candidateId = null,
            Guid? stageId = null,
            bool isAutomationOriginated = false)
        {
            Calls.Add((kind, ticketId, candidateId, stageId, isAutomationOriginated));
            return Task.CompletedTask;
        }
    }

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

    private TicketService BuildTicketServiceWithSpy(SpyAutomationTriggerService spy)
        => GetService<TicketService>(
            GetJobAuthorizationService(),
            GetService<AuditService>(),
            new Nullref.HireHub.Services.Core.Filtering.TicketFilterEvaluator(),
            GetTicketEmailService(),
            GetTransitionRuleEvaluationService(),
            GetTransitionEffectExecutionService(),
            spy);

    private CandidateService BuildCandidateServiceWithSpy(SpyAutomationTriggerService spy)
        => GetService<CandidateService>(
            GetService<Nullref.HireHub.Services.Core.Features.Audit.Services.AuditService>(),
            new Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services.FakeResumeStorageService(),
            new Nullref.HireHub.Services.Core.Tests.Features.Candidate.Services.FakeResumeParsingService(null),
            GetJobAuthorizationService(),
            spy);

    [Fact]
    public async Task TicketServiceCreate_CallsFireExactlyOnce_WithTicketCreatedAndTheNewTicketId()
    {
        var (pipelineId, stages) = SeededStages();
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();

        var spy = new SpyAutomationTriggerService();
        var ticketService = BuildTicketServiceWithSpy(spy);

        var created = await ticketService.Create(new CreateTicketModel { Title = "New ticket", CandidateId = candidate.Id, JobId = job.Id });

        var call = Assert.Single(spy.Calls);
        Assert.Equal(AutomationTriggerKindConstants.TicketCreated, call.Kind);
        Assert.Equal(created.Id, call.TicketId);
        Assert.False(call.IsAutomationOriginated);
    }

    [Fact]
    public async Task TicketServiceMoveStage_CallsFireExactlyOnce_WithTicketEnteredStageAndTheTargetStage()
    {
        var (pipelineId, stages) = SeededStages();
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
            CurrentStageId = stages[0],
            CurrentStageEnteredAt = DateTime.UtcNow,
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();

        var spy = new SpyAutomationTriggerService();
        var ticketService = BuildTicketServiceWithSpy(spy);

        await ticketService.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[1] });

        var call = Assert.Single(spy.Calls);
        Assert.Equal(AutomationTriggerKindConstants.TicketEnteredStage, call.Kind);
        Assert.Equal(ticket.Id, call.TicketId);
        Assert.Equal(stages[1], call.StageId);
        Assert.False(call.IsAutomationOriginated);
    }

    [Fact]
    public async Task TicketServiceMoveStage_PassesIsAutomationOriginatedThrough()
    {
        var (pipelineId, stages) = SeededStages();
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
            CurrentStageId = stages[0],
            CurrentStageEnteredAt = DateTime.UtcNow,
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();

        var spy = new SpyAutomationTriggerService();
        var ticketService = BuildTicketServiceWithSpy(spy);

        await ticketService.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[1], IsAutomationOriginated = true });

        var call = Assert.Single(spy.Calls);
        Assert.True(call.IsAutomationOriginated);
    }

    [Fact]
    public async Task CandidateServiceCreate_CallsFireExactlyOnce_WithCandidateCreatedAndTheNewCandidateId()
    {
        var spy = new SpyAutomationTriggerService();
        var candidateService = BuildCandidateServiceWithSpy(spy);

        var created = await candidateService.Create(new CreateCandidateModel { FirstName = "Grace", LastName = "Hopper" });

        var call = Assert.Single(spy.Calls);
        Assert.Equal(AutomationTriggerKindConstants.CandidateCreated, call.Kind);
        Assert.Equal(created.Id, call.CandidateId);
        Assert.False(call.IsAutomationOriginated);
    }

    [Fact]
    public async Task CandidateServiceAddTag_CallsFireExactlyOnce_WithTagAppliedAndTheCandidateId()
    {
        var spy = new SpyAutomationTriggerService();
        var candidateService = BuildCandidateServiceWithSpy(spy);
        var created = await candidateService.Create(new CreateCandidateModel { FirstName = "Grace", LastName = "Hopper" });
        spy.Calls.Clear(); // drop the CandidateCreated call from setup above

        await candidateService.AddTag(created.Id, new AddCandidateTagModel { Tag = "priority" });

        var call = Assert.Single(spy.Calls);
        Assert.Equal(AutomationTriggerKindConstants.TagApplied, call.Kind);
        Assert.Equal(created.Id, call.CandidateId);
    }

    [Fact]
    public async Task CandidateServiceAddTag_DoesNotCallFire_OnTheIdempotentDuplicateTagNoOp()
    {
        var spy = new SpyAutomationTriggerService();
        var candidateService = BuildCandidateServiceWithSpy(spy);
        var created = await candidateService.Create(new CreateCandidateModel { FirstName = "Grace", LastName = "Hopper" });
        await candidateService.AddTag(created.Id, new AddCandidateTagModel { Tag = "priority" });
        spy.Calls.Clear();

        await candidateService.AddTag(created.Id, new AddCandidateTagModel { Tag = "priority" }); // duplicate -- idempotent no-op

        Assert.Empty(spy.Calls);
    }
}
