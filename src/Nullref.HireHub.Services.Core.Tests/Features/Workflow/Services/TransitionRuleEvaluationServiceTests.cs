using Nullref.HireHub.Services.Core.Features.Workflow.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Workflow.Services;

/// <summary>TIER0-CHUNK16-SPEC.md §10 — one test per rule kind, a passing and a failing case, plus
/// ResolveStageTransition's specific-beats-global precedence (§0 Decision 8) and its null result
/// when nothing is configured. Each [Fact] gets its own fresh in-memory database (TestBase's own
/// per-instance-per-test setup), so distinct StageTransitions across different [Fact]s never
/// collide on the (PipelineId, FromStageId, ToStageId) uniqueness rule; within one [Fact] that
/// needs two rule instances, a different ToStageId is used for each.</summary>
public class TransitionRuleEvaluationServiceTests : TestBase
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

    private (Guid TicketId, Guid JobId, Guid CandidateId) SeedTicket(Guid pipelineId, Guid stageId, DateTime? currentStageEnteredAt = null)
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
            CurrentStageEnteredAt = currentStageEnteredAt ?? DateTime.UtcNow,
            PortalToken = Guid.NewGuid().ToString("N"),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();

        return (ticket.Id, job.Id, candidate.Id);
    }

    private async Task<Guid> CreateTransitionWithRule(
        Guid pipelineId, Guid fromStageId, Guid toStageId, RuleKindConstants ruleKind, TransitionRuleConfigModel config, RulePhaseConstants phase = RulePhaseConstants.Validator)
    {
        var workflowService = GetWorkflowService();
        var transition = await workflowService.Create(new CreateStageTransitionModel
        {
            PipelineId = pipelineId,
            FromStageId = fromStageId,
            ToStageId = toStageId,
            Name = $"t-{Guid.NewGuid():N}",
        });
        await workflowService.AddRule(transition.Id, new CreateTransitionRuleModel
        {
            RuleKind = ruleKind,
            Phase = phase,
            Ordinal = 0,
            Config = config,
        });
        return transition.Id;
    }

    private void GrantJobRole(Guid jobId, Guid userId, JobRoleConstants role)
    {
        using var context = OpenTenantContext();
        context.JobRoleActor.Add(new TenantEntity.JobRoleActor { JobId = jobId, UserId = userId, JobRole = role });
        context.SaveChanges();
    }

    private void SetCustomFieldValue(Guid ticketId, Guid fieldId, string? value)
    {
        using var context = OpenTenantContext();
        var ticket = context.Ticket.Single(x => x.Id == ticketId);
        ticket.CustomFieldValues = new Dictionary<Guid, string?> { [fieldId] = value };
        context.SaveChanges();
    }

    private Guid SeedScorecardSubmission(Guid ticketId, Guid interviewerUserId, ScorecardSubmissionStatusConstants status)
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

        var kit = new TenantEntity.InterviewKit { InterviewPanelId = panel.Id };
        context.InterviewKit.Add(kit);
        context.SaveChanges();

        var submission = new TenantEntity.ScorecardSubmission
        {
            InterviewKitId = kit.Id,
            InterviewerUserId = interviewerUserId,
            Status = status,
            SubmittedAt = status == ScorecardSubmissionStatusConstants.Submitted ? DateTime.UtcNow : null,
        };
        context.ScorecardSubmission.Add(submission);
        context.SaveChanges();

        return submission.Id;
    }

    private Guid SeedInterviewPanel(Guid ticketId, DateTime scheduledEnd, InterviewPanelStatusConstants status = InterviewPanelStatusConstants.Scheduled)
    {
        using var context = OpenTenantContext();
        var panel = new TenantEntity.InterviewPanel
        {
            TicketId = ticketId,
            Status = status,
            ScheduledStart = scheduledEnd.AddHours(-1),
            ScheduledEnd = scheduledEnd,
        };
        context.InterviewPanel.Add(panel);
        context.SaveChanges();
        return panel.Id;
    }

    private Guid SeedOpening(Guid jobId, OpeningApprovalStatusConstants approvalStatus, DateTime? closedAt = null, Guid? filledByTicketId = null)
    {
        using var context = OpenTenantContext();
        var opening = new TenantEntity.Opening
        {
            JobId = jobId,
            OpeningCode = $"OPN-{Guid.NewGuid():N}",
            ApprovalStatus = approvalStatus,
            ClosedAt = closedAt,
            FilledByTicketId = filledByTicketId,
        };
        context.Opening.Add(opening);
        context.SaveChanges();
        return opening.Id;
    }

    // ---- ActorHasJobRole ----

    [Fact]
    public async Task ActorHasJobRole_PassesForAUserWithTheRole_FailsForOneWithout()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, jobId, _) = SeedTicket(pipelineId, stages[0]);
        var evaluator = GetTransitionRuleEvaluationService();

        var withRole = Guid.NewGuid();
        GrantJobRole(jobId, withRole, JobRoleConstants.HiringManager);
        var without = Guid.NewGuid();

        var transitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[1], RuleKindConstants.ActorHasJobRole,
            new TransitionRuleConfigModel { JobRole = JobRoleConstants.HiringManager });

        Assert.True((await evaluator.EvaluateAll(transitionId, ticketId, withRole)).Passed);
        Assert.False((await evaluator.EvaluateAll(transitionId, ticketId, without)).Passed);
    }

    // ---- HasPassedStage ----

    [Fact]
    public async Task HasPassedStage_PassesForARealTransitionIntoTheTargetStage_AndForAWasSkippedOne()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[3]);
        var evaluator = GetTransitionRuleEvaluationService();

        using (var context = OpenTenantContext())
        {
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
            {
                TicketId = ticketId,
                FromStageId = stages[0],
                ToStageId = stages[1],
                OccurredAt = DateTime.UtcNow,
                WasSkipped = false,
                IsAutomated = false,
            });
            context.SaveChanges();
        }

        var realPassTransitionId = await CreateTransitionWithRule(
            pipelineId, stages[3], stages[4], RuleKindConstants.HasPassedStage,
            new TransitionRuleConfigModel { StageId = stages[1] });
        Assert.True((await evaluator.EvaluateAll(realPassTransitionId, ticketId, Guid.NewGuid())).Passed);

        using (var context = OpenTenantContext())
        {
            context.TicketStageTransition.Add(new TenantEntity.TicketStageTransition
            {
                TicketId = ticketId,
                FromStageId = stages[0],
                ToStageId = stages[2],
                OccurredAt = DateTime.UtcNow,
                WasSkipped = true,
                IsAutomated = false,
            });
            context.SaveChanges();
        }

        var skippedPassTransitionId = await CreateTransitionWithRule(
            pipelineId, stages[3], stages[5], RuleKindConstants.HasPassedStage,
            new TransitionRuleConfigModel { StageId = stages[2] });
        Assert.True((await evaluator.EvaluateAll(skippedPassTransitionId, ticketId, Guid.NewGuid())).Passed);
    }

    [Fact]
    public async Task HasPassedStage_FailsWhenTheTicketNeverReachedTheStage()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
        var evaluator = GetTransitionRuleEvaluationService();

        var transitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[1], RuleKindConstants.HasPassedStage,
            new TransitionRuleConfigModel { StageId = stages[4] });

        Assert.False((await evaluator.EvaluateAll(transitionId, ticketId, Guid.NewGuid())).Passed);
    }

    // ---- FieldRequired ----

    [Fact]
    public async Task FieldRequired_FailsWhenAbsentOrEmpty_PassesWhenSet()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
        var evaluator = GetTransitionRuleEvaluationService();
        var fieldId = Guid.NewGuid();

        // Absent key.
        var absentTransitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[1], RuleKindConstants.FieldRequired,
            new TransitionRuleConfigModel { CustomFieldId = fieldId });
        Assert.False((await evaluator.EvaluateAll(absentTransitionId, ticketId, Guid.NewGuid())).Passed);

        // Present but empty.
        SetCustomFieldValue(ticketId, fieldId, "");
        var emptyTransitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[2], RuleKindConstants.FieldRequired,
            new TransitionRuleConfigModel { CustomFieldId = fieldId });
        Assert.False((await evaluator.EvaluateAll(emptyTransitionId, ticketId, Guid.NewGuid())).Passed);

        // Present and non-empty.
        SetCustomFieldValue(ticketId, fieldId, "Answer");
        var setTransitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[3], RuleKindConstants.FieldRequired,
            new TransitionRuleConfigModel { CustomFieldId = fieldId });
        Assert.True((await evaluator.EvaluateAll(setTransitionId, ticketId, Guid.NewGuid())).Passed);
    }

    // ---- CustomFieldMatches ----

    [Fact]
    public async Task CustomFieldMatches_Equals_PassesOnMatch_FailsOnMismatch()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
        var evaluator = GetTransitionRuleEvaluationService();
        var fieldId = Guid.NewGuid();
        SetCustomFieldValue(ticketId, fieldId, "west");

        var matchTransitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[1], RuleKindConstants.CustomFieldMatches,
            new TransitionRuleConfigModel { CustomFieldId = fieldId, Operator = FilterOperatorConstants.Equals, Value = "west" });
        Assert.True((await evaluator.EvaluateAll(matchTransitionId, ticketId, Guid.NewGuid())).Passed);

        var mismatchTransitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[2], RuleKindConstants.CustomFieldMatches,
            new TransitionRuleConfigModel { CustomFieldId = fieldId, Operator = FilterOperatorConstants.Equals, Value = "east" });
        Assert.False((await evaluator.EvaluateAll(mismatchTransitionId, ticketId, Guid.NewGuid())).Passed);
    }

    [Fact]
    public async Task CustomFieldMatches_GreaterThan_MatchesTicketFilterEvaluatorsSameFixtureValueBothWays()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
        var evaluator = GetTransitionRuleEvaluationService();
        var fieldId = Guid.NewGuid();
        SetCustomFieldValue(ticketId, fieldId, "10");

        // 10 > 5 -> passes.
        var passTransitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[1], RuleKindConstants.CustomFieldMatches,
            new TransitionRuleConfigModel { CustomFieldId = fieldId, Operator = FilterOperatorConstants.GreaterThan, Value = "5" });
        Assert.True((await evaluator.EvaluateAll(passTransitionId, ticketId, Guid.NewGuid())).Passed);

        // 10 > 20 -> fails, same fixture value ("10") tested the other way.
        var failTransitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[2], RuleKindConstants.CustomFieldMatches,
            new TransitionRuleConfigModel { CustomFieldId = fieldId, Operator = FilterOperatorConstants.GreaterThan, Value = "20" });
        Assert.False((await evaluator.EvaluateAll(failTransitionId, ticketId, Guid.NewGuid())).Passed);
    }

    // ---- MinScorecards ----

    [Fact]
    public async Task MinScorecards_CountsOnlySubmittedSubmissionsAcrossPanelsForThisTicket()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
        var (otherTicketId, _, _) = SeedTicket(pipelineId, stages[0]);
        var evaluator = GetTransitionRuleEvaluationService();

        SeedScorecardSubmission(ticketId, Guid.NewGuid(), ScorecardSubmissionStatusConstants.Submitted);
        SeedScorecardSubmission(ticketId, Guid.NewGuid(), ScorecardSubmissionStatusConstants.Draft);
        SeedScorecardSubmission(otherTicketId, Guid.NewGuid(), ScorecardSubmissionStatusConstants.Submitted);

        var needsTwoTransitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[1], RuleKindConstants.MinScorecards,
            new TransitionRuleConfigModel { MinCount = 2 });
        Assert.False((await evaluator.EvaluateAll(needsTwoTransitionId, ticketId, Guid.NewGuid())).Passed);

        SeedScorecardSubmission(ticketId, Guid.NewGuid(), ScorecardSubmissionStatusConstants.Submitted);

        var needsTwoTransitionId2 = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[2], RuleKindConstants.MinScorecards,
            new TransitionRuleConfigModel { MinCount = 2 });
        Assert.True((await evaluator.EvaluateAll(needsTwoTransitionId2, ticketId, Guid.NewGuid())).Passed);
    }

    // ---- NotSameActorAs ----

    [Fact]
    public async Task NotSameActorAs_FailsForTheSubmitter_PassesForADifferentActorAndForADraftSubmitter()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
        var evaluator = GetTransitionRuleEvaluationService();

        var submitter = Guid.NewGuid();
        var draftSubmitter = Guid.NewGuid();
        var stranger = Guid.NewGuid();

        SeedScorecardSubmission(ticketId, submitter, ScorecardSubmissionStatusConstants.Submitted);
        SeedScorecardSubmission(ticketId, draftSubmitter, ScorecardSubmissionStatusConstants.Draft);

        var config = new TransitionRuleConfigModel { CompareTo = NotSameActorAsSourceConstants.ScorecardSubmitter };
        var transitionId = await CreateTransitionWithRule(pipelineId, stages[0], stages[1], RuleKindConstants.NotSameActorAs, config);

        Assert.False((await evaluator.EvaluateAll(transitionId, ticketId, submitter)).Passed);
        Assert.True((await evaluator.EvaluateAll(transitionId, ticketId, stranger)).Passed);
        Assert.True((await evaluator.EvaluateAll(transitionId, ticketId, draftSubmitter)).Passed);
    }

    // ---- AllInterviewsComplete ----

    [Fact]
    public async Task AllInterviewsComplete_PassesWhenEveryNonCancelledPanelHasConcluded()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
        var evaluator = GetTransitionRuleEvaluationService();

        SeedInterviewPanel(ticketId, DateTime.UtcNow.AddDays(-1));
        SeedInterviewPanel(ticketId, DateTime.UtcNow.AddDays(-2));

        var transitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[1], RuleKindConstants.AllInterviewsComplete, new TransitionRuleConfigModel());
        Assert.True((await evaluator.EvaluateAll(transitionId, ticketId, Guid.NewGuid())).Passed);
    }

    [Fact]
    public async Task AllInterviewsComplete_FailsWhenOneIsStillInTheFuture()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
        var evaluator = GetTransitionRuleEvaluationService();

        SeedInterviewPanel(ticketId, DateTime.UtcNow.AddDays(-1));
        SeedInterviewPanel(ticketId, DateTime.UtcNow.AddDays(1));

        var transitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[1], RuleKindConstants.AllInterviewsComplete, new TransitionRuleConfigModel());
        Assert.False((await evaluator.EvaluateAll(transitionId, ticketId, Guid.NewGuid())).Passed);
    }

    [Fact]
    public async Task AllInterviewsComplete_PassesWhenTheOnlyPanelIsCancelled()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
        var evaluator = GetTransitionRuleEvaluationService();

        SeedInterviewPanel(ticketId, DateTime.UtcNow.AddDays(1), InterviewPanelStatusConstants.Cancelled);

        var transitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[1], RuleKindConstants.AllInterviewsComplete, new TransitionRuleConfigModel());
        Assert.True((await evaluator.EvaluateAll(transitionId, ticketId, Guid.NewGuid())).Passed);
    }

    // ---- OpeningApproved ----

    [Fact]
    public async Task OpeningApproved_PassesWhenAnApprovedOpenUnfilledOpeningExists()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, jobId, _) = SeedTicket(pipelineId, stages[0]);
        var evaluator = GetTransitionRuleEvaluationService();

        SeedOpening(jobId, OpeningApprovalStatusConstants.Approved);

        var transitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[1], RuleKindConstants.OpeningApproved, new TransitionRuleConfigModel());
        Assert.True((await evaluator.EvaluateAll(transitionId, ticketId, Guid.NewGuid())).Passed);
    }

    [Fact]
    public async Task OpeningApproved_FailsWhenTheOnlyOpeningIsFilledClosedOrNotApproved()
    {
        var (pipelineId, stages) = SeededStages();
        var (ticketId, jobId, _) = SeedTicket(pipelineId, stages[0]);
        var evaluator = GetTransitionRuleEvaluationService();

        SeedOpening(jobId, OpeningApprovalStatusConstants.Approved, filledByTicketId: Guid.NewGuid());
        SeedOpening(jobId, OpeningApprovalStatusConstants.Approved, closedAt: DateTime.UtcNow);
        SeedOpening(jobId, OpeningApprovalStatusConstants.Pending);

        var transitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[1], RuleKindConstants.OpeningApproved, new TransitionRuleConfigModel());
        Assert.False((await evaluator.EvaluateAll(transitionId, ticketId, Guid.NewGuid())).Passed);
    }

    // ---- DaysInStageAtLeast ----

    [Fact]
    public async Task DaysInStageAtLeast_PassesAndFailsAtTheBoundary()
    {
        var (pipelineId, stages) = SeededStages();
        var evaluator = GetTransitionRuleEvaluationService();

        // Comfortably past the 5-day threshold -> passes.
        var (pastTicketId, _, _) = SeedTicket(pipelineId, stages[0], DateTime.UtcNow.AddDays(-5).AddMinutes(-1));
        var pastTransitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[1], RuleKindConstants.DaysInStageAtLeast,
            new TransitionRuleConfigModel { Days = 5 });
        Assert.True((await evaluator.EvaluateAll(pastTransitionId, pastTicketId, Guid.NewGuid())).Passed);

        // Just short of the threshold -> fails.
        var (recentTicketId, _, _) = SeedTicket(pipelineId, stages[0], DateTime.UtcNow.AddDays(-4));
        var recentTransitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[2], RuleKindConstants.DaysInStageAtLeast,
            new TransitionRuleConfigModel { Days = 5 });
        Assert.False((await evaluator.EvaluateAll(recentTransitionId, recentTicketId, Guid.NewGuid())).Passed);
    }

    // ---- HasAttachment ----

    [Fact]
    public async Task HasAttachment_PassesAndFailsOnCandidateResumeFileNamePresence()
    {
        var (pipelineId, stages) = SeededStages();
        var evaluator = GetTransitionRuleEvaluationService();

        var (withResumeTicketId, _, withResumeCandidateId) = SeedTicket(pipelineId, stages[0]);
        using (var context = OpenTenantContext())
        {
            context.Candidate.Single(x => x.Id == withResumeCandidateId).ResumeFileName = "resume.pdf";
            context.SaveChanges();
        }

        var passTransitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[1], RuleKindConstants.HasAttachment, new TransitionRuleConfigModel());
        Assert.True((await evaluator.EvaluateAll(passTransitionId, withResumeTicketId, Guid.NewGuid())).Passed);

        var (withoutResumeTicketId, _, _) = SeedTicket(pipelineId, stages[0]);
        var failTransitionId = await CreateTransitionWithRule(
            pipelineId, stages[0], stages[2], RuleKindConstants.HasAttachment, new TransitionRuleConfigModel());
        Assert.False((await evaluator.EvaluateAll(failTransitionId, withoutResumeTicketId, Guid.NewGuid())).Passed);
    }

    // ---- ResolveStageTransition ----

    [Fact]
    public async Task ResolveStageTransition_PrefersASpecificTransitionOverAGlobalOneToTheSameToStage()
    {
        var (pipelineId, stages) = SeededStages();
        var workflowService = GetWorkflowService();
        var evaluator = GetTransitionRuleEvaluationService();

        var global = await workflowService.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = null, ToStageId = stages[5], Name = "Global reject" });
        var specific = await workflowService.Create(new CreateStageTransitionModel { PipelineId = pipelineId, FromStageId = stages[0], ToStageId = stages[5], Name = "Specific reject" });

        var resolved = await evaluator.ResolveStageTransition(pipelineId, stages[0], stages[5]);

        Assert.Equal(specific.Id, resolved);
        Assert.NotEqual(global.Id, resolved);
    }

    [Fact]
    public async Task ResolveStageTransition_ReturnsNullWhenNothingIsConfiguredForThePair()
    {
        var (pipelineId, stages) = SeededStages();
        var evaluator = GetTransitionRuleEvaluationService();

        var resolved = await evaluator.ResolveStageTransition(pipelineId, stages[0], stages[1]);

        Assert.Null(resolved);
    }
}
