using Nullref.HireHub.Services.Core.Features.Automation.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Automation.Services;

/// <summary>TIER0-CHUNK17-SPEC.md Section 10 -- IAutomationTriggerService.Fire: the kill switch,
/// the re-entrancy guard, trigger/job/condition matching, the DaysInStageAtLeast dedupe ledger,
/// and the batch cap. Every rule in this file uses a single AddNote action as its "did this rule
/// actually run" signal -- action-kind-specific behavior is AutomationActionExecutionServiceTests'
/// job, not this file's.</summary>
public class AutomationTriggerServiceTests : TestBase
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

    private void EnableAutomations()
    {
        using var context = OpenTenantContext();
        context.Company.Add(new TenantEntity.Company { Name = "Acme", AutomationsEnabled = true });
        context.SaveChanges();
    }

    private Guid SeedRule(
        AutomationTriggerKindConstants kind,
        Guid? jobId = null,
        Guid? triggerStageId = null,
        int? triggerDays = null,
        TenantEntity.FilterNode? condition = null,
        bool isActive = true)
    {
        using var context = OpenTenantContext();
        var rule = new TenantEntity.AutomationRule
        {
            Name = $"rule-{Guid.NewGuid():N}",
            JobId = jobId,
            TriggerKind = kind,
            TriggerStageId = triggerStageId,
            TriggerDays = triggerDays,
            Condition = condition,
            IsActive = isActive,
        };
        context.AutomationRule.Add(rule);
        context.SaveChanges();

        context.AutomationAction.Add(new TenantEntity.AutomationAction
        {
            AutomationRuleId = rule.Id,
            ActionKind = AutomationActionKindConstants.AddNote,
            Config = new TenantEntity.AutomationActionConfig { Value = "automated note" },
            Ordinal = 0,
        });
        context.SaveChanges();

        return rule.Id;
    }

    private List<TenantEntity.AutomationRun> GetRuns(Guid ruleId)
    {
        using var context = OpenTenantContext();
        return context.AutomationRun.Where(x => x.AutomationRuleId == ruleId).ToList();
    }

    [Fact]
    public async Task Fire_NoOps_WhenAutomationsDisabled()
    {
        // No Company row seeded at all -- AutomationsEnabled defaults false either way (Section 0
        // Decision 15b), so Fire must no-op with zero AutomationRun rows written.
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[1]);
        var ruleId = SeedRule(AutomationTriggerKindConstants.TicketEnteredStage, triggerStageId: stages[1]);
        var trigger = GetAutomationTriggerService();

        await trigger.Fire(AutomationTriggerKindConstants.TicketEnteredStage, ticketId: ticketId, stageId: stages[1]);

        Assert.Empty(GetRuns(ruleId));
    }

    [Fact]
    public async Task Fire_NoOps_WhenIsAutomationOriginated_RegardlessOfMatchingRules()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[1]);
        var ruleId = SeedRule(AutomationTriggerKindConstants.TicketEnteredStage, triggerStageId: stages[1]);
        var trigger = GetAutomationTriggerService();

        await trigger.Fire(
            AutomationTriggerKindConstants.TicketEnteredStage,
            ticketId: ticketId,
            stageId: stages[1],
            isAutomationOriginated: true);

        Assert.Empty(GetRuns(ruleId));
    }

    [Fact]
    public async Task Fire_TicketEnteredStage_MatchesSpecificAndAnyStage_NotAnotherStage()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[1]);

        var specificRuleId = SeedRule(AutomationTriggerKindConstants.TicketEnteredStage, triggerStageId: stages[1]);
        var anyStageRuleId = SeedRule(AutomationTriggerKindConstants.TicketEnteredStage, triggerStageId: null);
        var otherStageRuleId = SeedRule(AutomationTriggerKindConstants.TicketEnteredStage, triggerStageId: stages[2]);

        var trigger = GetAutomationTriggerService();
        await trigger.Fire(AutomationTriggerKindConstants.TicketEnteredStage, ticketId: ticketId, stageId: stages[1]);

        Assert.Single(GetRuns(specificRuleId));
        Assert.Single(GetRuns(anyStageRuleId));
        Assert.Empty(GetRuns(otherStageRuleId));
    }

    [Fact]
    public async Task Fire_JobScoping_OnlyFiresForItsOwnJob_NullJobFiresForAny()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketOnJobA, jobA, _) = SeedTicket(pipelineId, stages[0]);
        var (ticketOnJobB, jobB, _) = SeedTicket(pipelineId, stages[0]);
        Assert.NotEqual(jobA, jobB);

        var scopedToA = SeedRule(AutomationTriggerKindConstants.TicketCreated, jobId: jobA);
        var global = SeedRule(AutomationTriggerKindConstants.TicketCreated, jobId: null);

        var trigger = GetAutomationTriggerService();
        await trigger.Fire(AutomationTriggerKindConstants.TicketCreated, ticketId: ticketOnJobA);
        await trigger.Fire(AutomationTriggerKindConstants.TicketCreated, ticketId: ticketOnJobB);

        Assert.Single(GetRuns(scopedToA)); // only fired for the JobA ticket
        Assert.Equal(2, GetRuns(global).Count); // fired for both
    }

    [Fact]
    public async Task Fire_Condition_OnlyFiresWhenItPasses()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (assignedTicketId, _, _) = SeedTicket(pipelineId, stages[0]);
        var (unassignedTicketId, _, _) = SeedTicket(pipelineId, stages[0]);

        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == assignedTicketId).AssignedToUserId = Guid.NewGuid();
            context.SaveChanges();
        }

        var condition = new TenantEntity.FilterNode
        {
            NodeType = FilterNodeTypeConstants.Compare,
            Field = FilterFieldConstants.AssignedToUserId,
            Operator = FilterOperatorConstants.IsNotNull,
        };
        var ruleId = SeedRule(AutomationTriggerKindConstants.TicketCreated, condition: condition);

        var trigger = GetAutomationTriggerService();
        await trigger.Fire(AutomationTriggerKindConstants.TicketCreated, ticketId: assignedTicketId);
        await trigger.Fire(AutomationTriggerKindConstants.TicketCreated, ticketId: unassignedTicketId);

        var runs = GetRuns(ruleId);
        Assert.Equal(2, runs.Count); // one row per firing either way -- audit answers "why not" too
        Assert.True(runs.Single(x => x.TicketId == assignedTicketId).ConditionPassed);
        Assert.False(runs.Single(x => x.TicketId == unassignedTicketId).ConditionPassed);

        using var assertContext = OpenTenantContext();
        // The action (AddNote) only actually ran for the ticket whose condition passed.
        Assert.Single(assertContext.CandidateNote);
    }

    [Fact]
    public async Task Fire_WithinMilesOfCondition_Chunk68c_PassesForSomeoneWhoLivesNearTheJobsFacility()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (nearTicketId, nearJobId, nearCandidateId) = SeedTicket(pipelineId, stages[0]);
        var (farTicketId, farJobId, farCandidateId) = SeedTicket(pipelineId, stages[0]);

        using (var context = OpenTenantContext())
        {
            var client = new TenantEntity.Client { Name = "Mercy Health" };
            context.Client.Add(client);
            var facility = new TenantEntity.Facility { ClientId = client.Id, Name = "St. Mary's", PostalCode = "97201" };
            context.Facility.Add(facility);
            context.SaveChanges();
            context.Job.Single(x => x.Id == nearJobId).FacilityId = facility.Id;
            context.Job.Single(x => x.Id == farJobId).FacilityId = facility.Id;
            var centre = Nullref.HireHub.Geo.ZipCentroids.Shared.Find("97201")!.Value;
            var near = context.Candidate.Single(x => x.Id == nearCandidateId);
            near.HomeLatitude = centre.Latitude + 0.1;
            near.HomeLongitude = centre.Longitude;
            var far = context.Candidate.Single(x => x.Id == farCandidateId);
            far.HomeLatitude = centre.Latitude + 7;
            far.HomeLongitude = centre.Longitude;
            context.SaveChanges();
        }

        var condition = new TenantEntity.FilterNode
        {
            NodeType = FilterNodeTypeConstants.Compare,
            Field = FilterFieldConstants.WithinMilesOf,
            Operator = FilterOperatorConstants.LessThanOrEqual,
            Value = "50",
        };
        var ruleId = SeedRule(AutomationTriggerKindConstants.TicketCreated, condition: condition);

        var trigger = GetAutomationTriggerService();
        await trigger.Fire(AutomationTriggerKindConstants.TicketCreated, ticketId: nearTicketId);
        await trigger.Fire(AutomationTriggerKindConstants.TicketCreated, ticketId: farTicketId);

        var runs = GetRuns(ruleId);
        Assert.True(runs.Single(x => x.TicketId == nearTicketId).ConditionPassed);
        Assert.False(runs.Single(x => x.TicketId == farTicketId).ConditionPassed);
    }

    [Fact]
    public async Task Fire_NoCondition_AlwaysFiresOnATriggerMatch()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
        var ruleId = SeedRule(AutomationTriggerKindConstants.TicketCreated, condition: null);

        var trigger = GetAutomationTriggerService();
        await trigger.Fire(AutomationTriggerKindConstants.TicketCreated, ticketId: ticketId);

        Assert.True(GetRuns(ruleId).Single().ConditionPassed);
    }

    [Fact]
    public async Task Fire_DaysInStageAtLeast_DedupesUntilTheTicketReEntersTheStage()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0], DateTime.UtcNow.AddDays(-10));
        var ruleId = SeedRule(AutomationTriggerKindConstants.DaysInStageAtLeast, triggerDays: 5);

        var trigger = GetAutomationTriggerService();
        await trigger.Fire(AutomationTriggerKindConstants.DaysInStageAtLeast, ticketId: ticketId);
        await trigger.Fire(AutomationTriggerKindConstants.DaysInStageAtLeast, ticketId: ticketId);

        Assert.Single(GetRuns(ruleId)); // second firing deduped -- no new CurrentStageEnteredAt

        using (var context = OpenTenantContext())
        {
            // Simulates re-entering the stage well after the first firing's TriggeredAt (which
            // landed around UtcNow at Fire-call time above) -- reusing the same -10-day value
            // would still be BEFORE that TriggeredAt and so would still dedupe; this must be a
            // genuinely newer CurrentStageEnteredAt to prove the fresh-clock behavior.
            context.Ticket.Single(x => x.Id == ticketId).CurrentStageEnteredAt = DateTime.UtcNow.AddMinutes(1);
            context.SaveChanges();
        }

        await trigger.Fire(AutomationTriggerKindConstants.DaysInStageAtLeast, ticketId: ticketId);

        Assert.Equal(2, GetRuns(ruleId).Count); // re-entered the stage (fresh clock) -> fires again
    }

    [Fact]
    public async Task Fire_BatchCap_ExceedingItExecutesZeroActionsAndRecordsOneErrorRun()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();

        // Seed AutomationBatchMaxItems + 1 stale tickets so this rule's eligible-ticket count
        // exceeds the cap.
        var ticketIds = new List<Guid>();
        for (var i = 0; i <= AutomationTriggerService.AutomationBatchMaxItems; i++)
        {
            var (ticketId, _, _) = SeedTicket(pipelineId, stages[0], DateTime.UtcNow.AddDays(-10));
            ticketIds.Add(ticketId);
        }

        var ruleId = SeedRule(AutomationTriggerKindConstants.DaysInStageAtLeast, triggerDays: 5);

        var trigger = GetAutomationTriggerService();
        await trigger.Fire(AutomationTriggerKindConstants.DaysInStageAtLeast, ticketId: ticketIds[0]);

        var runs = GetRuns(ruleId);
        var run = Assert.Single(runs);
        Assert.False(run.ConditionPassed);
        Assert.Empty(run.ActionResults);
        Assert.Equal(AutomationTriggerService.BatchCapExceededError, run.Error);

        using var assertContext = OpenTenantContext();
        Assert.Empty(assertContext.CandidateNote);
    }

    // ---- Chunk 54c: AssignmentEndingInDays

    /// <summary>An Active assignment for the ticket that ends <paramref name="endsInDays"/> days from the real today (the trigger service reads the real clock).</summary>
    private Guid SeedEndingAssignment(Guid ticketId, Guid jobId, Guid candidateId, int endsInDays)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        using var context = OpenTenantContext();
        var assignment = new TenantEntity.Assignment
        {
            TicketId = ticketId, CandidateId = candidateId, JobId = jobId, StartDate = today.AddDays(-60), EndDate = today.AddDays(endsInDays),
        };
        context.Assignment.Add(assignment);
        context.SaveChanges();
        return assignment.Id;
    }

    [Fact]
    public async Task Fire_AssignmentEndingInDays_FiresOncePerTicket_EvenWhenAnExtensionBringsTheEndBackInsideTheWindow()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketId, jobId, candidateId) = SeedTicket(pipelineId, stages[0]);
        var assignmentId = SeedEndingAssignment(ticketId, jobId, candidateId, endsInDays: 10);
        var ruleId = SeedRule(AutomationTriggerKindConstants.AssignmentEndingInDays, triggerDays: 21);

        var trigger = GetAutomationTriggerService();
        await trigger.Fire(AutomationTriggerKindConstants.AssignmentEndingInDays, ticketId: ticketId);
        await trigger.Fire(AutomationTriggerKindConstants.AssignmentEndingInDays, ticketId: ticketId);

        Assert.Single(GetRuns(ruleId));

        // Extended far out and then (a later extension, or a correction) back inside the 21 days: still the same assignment, still no second email.
        using (var context = OpenTenantContext())
        {
            context.Assignment.Single(x => x.Id == assignmentId).EndDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(90);
            context.SaveChanges();
            context.Assignment.Single(x => x.Id == assignmentId).EndDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(15);
            context.SaveChanges();
        }

        await trigger.Fire(AutomationTriggerKindConstants.AssignmentEndingInDays, ticketId: ticketId);

        Assert.Single(GetRuns(ruleId));
        using var verify = OpenTenantContext();
        Assert.Single(verify.CandidateNote.ToList());   // the rule's one AddNote action ran exactly once
    }

    [Fact]
    public async Task Fire_AssignmentEndingInDays_EachRuleFiresOnceForTheSameTicket_SoOncePerAssignmentPerN()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketId, jobId, candidateId) = SeedTicket(pipelineId, stages[0]);
        SeedEndingAssignment(ticketId, jobId, candidateId, endsInDays: 5);
        var rule21 = SeedRule(AutomationTriggerKindConstants.AssignmentEndingInDays, triggerDays: 21);
        var rule7 = SeedRule(AutomationTriggerKindConstants.AssignmentEndingInDays, triggerDays: 7);

        var trigger = GetAutomationTriggerService();
        await trigger.Fire(AutomationTriggerKindConstants.AssignmentEndingInDays, ticketId: ticketId);
        await trigger.Fire(AutomationTriggerKindConstants.AssignmentEndingInDays, ticketId: ticketId);

        Assert.Single(GetRuns(rule21));
        Assert.Single(GetRuns(rule7));
    }

    [Fact]
    public async Task Fire_AssignmentEndingInDays_ADifferentAssignmentsTicketFiresSeparately()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (first, firstJob, firstCandidate) = SeedTicket(pipelineId, stages[0]);
        var (second, secondJob, secondCandidate) = SeedTicket(pipelineId, stages[0]);
        SeedEndingAssignment(first, firstJob, firstCandidate, endsInDays: 5);
        SeedEndingAssignment(second, secondJob, secondCandidate, endsInDays: 6);
        var ruleId = SeedRule(AutomationTriggerKindConstants.AssignmentEndingInDays, triggerDays: 21);

        var trigger = GetAutomationTriggerService();
        await trigger.Fire(AutomationTriggerKindConstants.AssignmentEndingInDays, ticketId: first);
        await trigger.Fire(AutomationTriggerKindConstants.AssignmentEndingInDays, ticketId: second);

        Assert.Equal(new[] {first, second}.OrderBy(x => x).ToArray(), GetRuns(ruleId).Select(x => x.TicketId!.Value).OrderBy(x => x).ToArray());
    }

    [Fact]
    public async Task Fire_AssignmentEndingInDays_BatchCap_ExceedingItExecutesZeroActionsAndRecordsOneErrorRun()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var ticketIds = new List<Guid>();
        for (var i = 0; i <= AutomationTriggerService.AutomationBatchMaxItems; i++)
        {
            var (ticketId, jobId, candidateId) = SeedTicket(pipelineId, stages[0]);
            SeedEndingAssignment(ticketId, jobId, candidateId, endsInDays: 10);
            ticketIds.Add(ticketId);
        }

        var ruleId = SeedRule(AutomationTriggerKindConstants.AssignmentEndingInDays, triggerDays: 21);

        await GetAutomationTriggerService().Fire(AutomationTriggerKindConstants.AssignmentEndingInDays, ticketId: ticketIds[0]);

        var run = Assert.Single(GetRuns(ruleId));
        Assert.False(run.ConditionPassed);
        Assert.Empty(run.ActionResults);
        Assert.Equal(AutomationTriggerService.BatchCapExceededError, run.Error);
    }

    [Fact]
    public async Task Fire_AssignmentEndingInDays_AssignmentsOutsideTheWindowDoNotCountTowardsTheCap()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketId, jobId, candidateId) = SeedTicket(pipelineId, stages[0]);
        SeedEndingAssignment(ticketId, jobId, candidateId, endsInDays: 10);
        for (var i = 0; i <= AutomationTriggerService.AutomationBatchMaxItems; i++)
        {
            var (other, otherJob, otherCandidate) = SeedTicket(pipelineId, stages[0]);
            SeedEndingAssignment(other, otherJob, otherCandidate, endsInDays: 200);   // nowhere near 21 days
        }

        var ruleId = SeedRule(AutomationTriggerKindConstants.AssignmentEndingInDays, triggerDays: 21);

        await GetAutomationTriggerService().Fire(AutomationTriggerKindConstants.AssignmentEndingInDays, ticketId: ticketId);

        var run = Assert.Single(GetRuns(ruleId));
        Assert.True(run.ConditionPassed);
        Assert.Null(run.Error);
    }

    [Fact]
    public void AnAssignmentEndingRule_NeedsOneToNinetyDays_AndOtherKindsAreUnchanged()
    {
        static bool Valid(AutomationTriggerKindConstants kind, int? days)
        {
            var model = new Nullref.HireHub.Services.Core.Features.Automation.Models.CreateAutomationRuleModel { Name = "r", TriggerKind = kind, TriggerDays = days };
            return !model.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(model)).Any();
        }

        Assert.True(Valid(AutomationTriggerKindConstants.AssignmentEndingInDays, 1));
        Assert.True(Valid(AutomationTriggerKindConstants.AssignmentEndingInDays, 90));
        Assert.False(Valid(AutomationTriggerKindConstants.AssignmentEndingInDays, null));
        Assert.False(Valid(AutomationTriggerKindConstants.AssignmentEndingInDays, 0));
        Assert.False(Valid(AutomationTriggerKindConstants.AssignmentEndingInDays, 91));
        Assert.True(Valid(AutomationTriggerKindConstants.TicketCreated, null));
    }

    // ---- Chunk 58b: SubmittalAwaitingFeedback

    private Guid SeedSubmittalFor(Guid ticketId, SubmittalStatusConstants status, double hoursAgo)
    {
        using var context = OpenTenantContext();
        var submittal = new TenantEntity.Submittal { TicketId = ticketId, SubmittedAt = DateTime.UtcNow.AddHours(-hoursAgo), SubmittedByUserId = Guid.NewGuid(), Status = status };
        context.Submittal.Add(submittal);
        context.SaveChanges();
        return submittal.Id;
    }

    [Fact]
    public async Task Fire_SubmittalAwaitingFeedback_FiresOncePerSubmittal_AndAResubmissionFiresAgain()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
        var first = SeedSubmittalFor(ticketId, SubmittalStatusConstants.Sent, hoursAgo: 60);
        var ruleId = SeedRule(AutomationTriggerKindConstants.SubmittalAwaitingFeedback);

        var trigger = GetAutomationTriggerService();
        await trigger.Fire(AutomationTriggerKindConstants.SubmittalAwaitingFeedback, ticketId: ticketId);
        await trigger.Fire(AutomationTriggerKindConstants.SubmittalAwaitingFeedback, ticketId: ticketId);

        Assert.Single(GetRuns(ruleId));

        // Withdrawn, then sent again: the new submittal is a new reason to fire once its own window has passed.
        using (var context = OpenTenantContext())
        {
            context.Submittal.Single(x => x.Id == first).Status = SubmittalStatusConstants.Withdrawn;
            context.SaveChanges();
        }

        await trigger.Fire(AutomationTriggerKindConstants.SubmittalAwaitingFeedback, ticketId: ticketId);
        Assert.Single(GetRuns(ruleId));   // nothing is waiting: no run

        // Sent again after the first run: a new submittal, so the rule fires for it once it is waiting.
        await Task.Delay(20);
        using (var context = OpenTenantContext())
        {
            context.Submittal.Add(new TenantEntity.Submittal { TicketId = ticketId, SubmittedAt = DateTime.UtcNow, SubmittedByUserId = Guid.NewGuid(), Status = SubmittalStatusConstants.Sent });
            context.SaveChanges();
        }

        await Task.Delay(20);
        await trigger.Fire(AutomationTriggerKindConstants.SubmittalAwaitingFeedback, ticketId: ticketId);

        Assert.Equal(2, GetRuns(ruleId).Count);
    }

    [Theory]
    [InlineData(SubmittalStatusConstants.InterviewRequested)]
    [InlineData(SubmittalStatusConstants.Declined)]
    [InlineData(SubmittalStatusConstants.Accepted)]
    [InlineData(SubmittalStatusConstants.Withdrawn)]
    public async Task Fire_SubmittalAwaitingFeedback_FiresNothing_WhenTheClientHasAnsweredOrItWasWithdrawn(SubmittalStatusConstants status)
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
        SeedSubmittalFor(ticketId, status, hoursAgo: 200);
        var ruleId = SeedRule(AutomationTriggerKindConstants.SubmittalAwaitingFeedback);

        await GetAutomationTriggerService().Fire(AutomationTriggerKindConstants.SubmittalAwaitingFeedback, ticketId: ticketId);

        Assert.Empty(GetRuns(ruleId));
    }

    [Fact]
    public async Task Fire_SubmittalAwaitingFeedback_BatchCap_ExceedingItRecordsOneErrorRun_AndCountsOnlyOverdueTickets()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var overdue = new List<Guid>();
        for (var i = 0; i <= AutomationTriggerService.AutomationBatchMaxItems; i++)
        {
            var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
            SeedSubmittalFor(ticketId, SubmittalStatusConstants.Sent, hoursAgo: 72);
            overdue.Add(ticketId);
        }

        var ruleId = SeedRule(AutomationTriggerKindConstants.SubmittalAwaitingFeedback);

        await GetAutomationTriggerService().Fire(AutomationTriggerKindConstants.SubmittalAwaitingFeedback, ticketId: overdue[0]);

        var run = Assert.Single(GetRuns(ruleId));
        Assert.False(run.ConditionPassed);
        Assert.Empty(run.ActionResults);
        Assert.Equal(AutomationTriggerService.BatchCapExceededError, run.Error);
    }

    [Fact]
    public async Task Fire_SubmittalAwaitingFeedback_StillInsideTheWindowTickets_DoNotCountTowardsTheCap()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
        SeedSubmittalFor(ticketId, SubmittalStatusConstants.Sent, hoursAgo: 72);
        for (var i = 0; i <= AutomationTriggerService.AutomationBatchMaxItems; i++)
        {
            var (other, _, _) = SeedTicket(pipelineId, stages[0]);
            SeedSubmittalFor(other, SubmittalStatusConstants.Sent, hoursAgo: 3);
        }

        var ruleId = SeedRule(AutomationTriggerKindConstants.SubmittalAwaitingFeedback);

        await GetAutomationTriggerService().Fire(AutomationTriggerKindConstants.SubmittalAwaitingFeedback, ticketId: ticketId);

        var run = Assert.Single(GetRuns(ruleId));
        Assert.True(run.ConditionPassed);
        Assert.Null(run.Error);
    }

    [Fact]
    public void ASubmittalAwaitingFeedbackRule_NeedsNoDays()
    {
        var model = new Nullref.HireHub.Services.Core.Features.Automation.Models.CreateAutomationRuleModel { Name = "r", TriggerKind = AutomationTriggerKindConstants.SubmittalAwaitingFeedback };

        Assert.Empty(model.Validate(new System.ComponentModel.DataAnnotations.ValidationContext(model)));
    }
}
