using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Workflow.Models;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Ticket.Services;

/// <summary>TIER0-CHUNK16-SPEC.md §10/§12 — MoveStage's rule-evaluation/effect-execution
/// integration and GetAvailableTransitions, including the "zero behavior change until someone
/// configures a transition" regression requirement (§12's definition of done).</summary>
public class TicketServiceWorkflowTests : TestBase
{
    private List<Guid> SeededStageIds()
    {
        using var context = OpenTenantContext();
        var pipelineId = context.Pipeline.Single(x => x.IsDefault).Id;
        return context.PipelineStage.Where(x => x.PipelineId == pipelineId).OrderBy(x => x.Ordinal).Select(x => x.Id).ToList();
    }

    private Guid DefaultPipelineId()
    {
        using var context = OpenTenantContext();
        return context.Pipeline.Single(x => x.IsDefault).Id;
    }

    private (Guid CandidateId, Guid JobId) SeedCandidateAndJob(Guid pipelineId)
    {
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };
        var job = new TenantEntity.Job { Title = "Staff Engineer", PipelineId = pipelineId };
        context.Candidate.Add(candidate);
        context.Job.Add(job);
        context.SaveChanges();
        return (candidate.Id, job.Id);
    }

    [Fact]
    public async Task MoveStage_WithNoConfiguredStageTransitionForThePair_BehavesExactlyAsBeforeThisChunk()
    {
        var pipelineId = DefaultPipelineId();
        var stages = SeededStageIds();
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var ticketService = GetTicketService();

        var (candidateId, jobId) = SeedCandidateAndJob(pipelineId);
        var ticket = await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var moved = await ticketService.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[1] });

        Assert.Equal(stages[1], moved.CurrentStageId);
    }

    [Fact]
    public async Task MoveStage_RejectsAMoveWhenAValidatorPhaseRuleFails_WithTheRulesMessage()
    {
        var pipelineId = DefaultPipelineId();
        var stages = SeededStageIds();
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var ticketService = GetTicketService();
        var workflowService = GetWorkflowService();

        var (candidateId, jobId) = SeedCandidateAndJob(pipelineId);
        var ticket = await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var transition = await workflowService.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "Advance" });
        await workflowService.AddRule(transition.Id, new CreateTransitionRuleModel
        {
            RuleKind = RuleKindConstants.HasAttachment,
            Phase = RulePhaseConstants.Validator,
            Ordinal = 0,
            ErrorMessage = "Resume required before advancing.",
        });

        var ex = await Assert.ThrowsAsync<CodedUnprocessableException>(
            () => ticketService.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[1] }));

        Assert.Contains("Resume required before advancing.", ex.Message);

        var unchanged = await ticketService.Get(ticket.Id);
        Assert.Equal(stages[0], unchanged.CurrentStageId);
    }

    [Fact]
    public async Task MoveStage_RejectsAMoveWhenAConditionPhaseRuleFailsAtSubmissionTimeToo()
    {
        var pipelineId = DefaultPipelineId();
        var stages = SeededStageIds();
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var ticketService = GetTicketService();
        var workflowService = GetWorkflowService();

        var (candidateId, jobId) = SeedCandidateAndJob(pipelineId);
        var ticket = await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var transition = await workflowService.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "Advance" });
        await workflowService.AddRule(transition.Id, new CreateTransitionRuleModel
        {
            // Condition-phase — purpose is UI-side hiding, but MoveStage must still enforce it
            // server-side (TIER0-CHUNK16-SPEC.md §0 Decision 5): the server never trusts that the
            // client only submits what it was shown.
            RuleKind = RuleKindConstants.HasAttachment,
            Phase = RulePhaseConstants.Condition,
            Ordinal = 0,
        });

        await Assert.ThrowsAsync<CodedUnprocessableException>(
            () => ticketService.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[1] }));
    }

    [Fact]
    public async Task MoveStage_SucceedsAndRunsConfiguredEffects_WhenAllRulesPass()
    {
        var pipelineId = DefaultPipelineId();
        var stages = SeededStageIds();
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var ticketService = GetTicketService();
        var workflowService = GetWorkflowService();

        var (candidateId, jobId) = SeedCandidateAndJob(pipelineId);
        var ticket = await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        var customFieldId = Guid.NewGuid();
        var transition = await workflowService.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "Advance" });
        await workflowService.AddEffect(transition.Id, new CreateTransitionEffectModel
        {
            EffectKind = EffectKindConstants.SetCustomField,
            Ordinal = 0,
            Config = new TransitionEffectConfigModel { CustomFieldId = customFieldId, Value = "automated" },
        });
        await workflowService.AddEffect(transition.Id, new CreateTransitionEffectModel
        {
            EffectKind = EffectKindConstants.AddNote,
            Ordinal = 1,
            Config = new TransitionEffectConfigModel { Value = "Auto-advanced" },
        });

        var moved = await ticketService.MoveStage(ticket.Id, new MoveTicketStageModel { StageId = stages[1] });

        Assert.Equal(stages[1], moved.CurrentStageId);
        Assert.Equal("automated", moved.CustomFieldValues[customFieldId]);

        var history = (await ticketService.GetHistory(ticket.Id)).Items;
        Assert.Equal("Auto-advanced", history.Last().Note);
    }

    [Fact]
    public async Task BulkMoveStage_OneTicketFailsAConfiguredRule_OthersStillSucceed_FailingOneReportsTheRulesMessage()
    {
        var pipelineId = DefaultPipelineId();
        var stages = SeededStageIds();
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var ticketService = GetTicketService();
        var workflowService = GetWorkflowService();

        var transition = await workflowService.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "Advance" });
        await workflowService.AddRule(transition.Id, new CreateTransitionRuleModel
        {
            RuleKind = RuleKindConstants.HasAttachment,
            Phase = RulePhaseConstants.Validator,
            Ordinal = 0,
            ErrorMessage = "Resume required before advancing.",
        });

        var (candidate1, job1) = SeedCandidateAndJob(pipelineId);
        var ticketWithResume = await ticketService.Create(new CreateTicketModel { Title = "has-resume", CandidateId = candidate1, JobId = job1 });
        using (var context = OpenTenantContext())
        {
            context.Candidate.Single(x => x.Id == candidate1).ResumeFileName = "resume.pdf";
            context.SaveChanges();
        }

        var (candidate2, job2) = SeedCandidateAndJob(pipelineId);
        var ticketWithoutResume = await ticketService.Create(new CreateTicketModel { Title = "no-resume", CandidateId = candidate2, JobId = job2 });

        var results = (await ticketService.BulkMoveStage(new BulkMoveStageModel
        {
            TicketIds = [ticketWithResume.Id, ticketWithoutResume.Id],
            ToStageId = stages[1],
        })).Items;

        Assert.Equal(2, results.Count);

        var succeeded = results.Single(x => x.TicketId == ticketWithResume.Id);
        var failed = results.Single(x => x.TicketId == ticketWithoutResume.Id);

        Assert.True(succeeded.Succeeded);
        Assert.False(failed.Succeeded);
        Assert.NotNull(failed.Error);
        Assert.Contains("Resume required before advancing.", failed.Error!);

        var movedTicket = await ticketService.Get(ticketWithResume.Id);
        Assert.Equal(stages[1], movedTicket.CurrentStageId);

        var unmovedTicket = await ticketService.Get(ticketWithoutResume.Id);
        Assert.Equal(stages[0], unmovedTicket.CurrentStageId);
    }

    [Fact]
    public async Task GetAvailableTransitions_ReturnsEveryReachableStage_MarksARuleFailingOneUnavailable_NeverOmitsAStage()
    {
        var pipelineId = DefaultPipelineId();
        var stages = SeededStageIds();
        SignInAsUserWithPermissions(PermissionConstants.MoveTicketStage);
        var ticketService = GetTicketService();
        var workflowService = GetWorkflowService();

        var (candidateId, jobId) = SeedCandidateAndJob(pipelineId);
        var ticket = await ticketService.Create(new CreateTicketModel { Title = "t", CandidateId = candidateId, JobId = jobId });

        // A Condition-phase rule on the stages[1] transition that this ticket currently fails.
        var transition = await workflowService.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[1], Name = "Advance" });
        await workflowService.AddRule(transition.Id, new CreateTransitionRuleModel
        {
            RuleKind = RuleKindConstants.HasAttachment,
            Phase = RulePhaseConstants.Condition,
            Ordinal = 0,
            ErrorMessage = "Resume required before advancing.",
        });

        var available = (await ticketService.GetAvailableTransitions(ticket.Id)).Items;

        // Never omits a reachable stage: every OTHER stage in the pipeline is present, including
        // the one with a failing rule.
        var otherStageIds = stages.Where(x => x != stages[0]).ToList();
        Assert.Equal(otherStageIds.Count, available.Count);
        foreach (var stageId in otherStageIds)
            Assert.Contains(available, x => x.StageId == stageId);

        var blocked = available.Single(x => x.StageId == stages[1]);
        Assert.False(blocked.IsAvailable);
        Assert.Contains("Resume required before advancing.", blocked.DisabledReasons);
        Assert.Equal(transition.Id, blocked.StageTransitionId);

        // A stage the workflow allows a move to, whose transition has no rules, is available. The default workflow lets a ticket on
        // the first stage go to Interview ("Fast-track"), and Create materialised that row, so it resolves to a transition.
        var unconfigured = available.Single(x => x.StageId == stages[2]);
        Assert.True(unconfigured.IsAvailable);
        Assert.Empty(unconfigured.DisabledReasons);
        Assert.NotNull(unconfigured.StageTransitionId);

        // A stage the workflow does not allow a move to (Offer straight from the first stage) is listed but unavailable, with the
        // workflow's reason, and has no transition.
        var refused = available.Single(x => x.StageId == stages[3]);
        Assert.False(refused.IsAvailable);
        Assert.Null(refused.StageTransitionId);
        Assert.Contains(refused.DisabledReasons, x => x.Contains("does not allow moving"));
    }
}
