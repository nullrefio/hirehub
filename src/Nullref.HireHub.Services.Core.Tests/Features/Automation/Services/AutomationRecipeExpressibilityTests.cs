using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.Automation.Services;

/// <summary>TIER0-CHUNK17-SPEC.md Section 10's recipe-expressibility tests (Section 0 Decision
/// 14) -- one test per named FEATURES.md Section 5.4 recipe, proving the trigger + optional
/// condition + ordered-actions shape can express it and fires correctly against a fixture. No
/// recipe content is seeded anywhere else in this chunk -- these tests exist only to prove the
/// engine can express what FEATURES.md names, not to ship the recipes themselves.</summary>
public class AutomationRecipeExpressibilityTests : TestBase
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
        var candidate = new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = "ada@example.com" };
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

    private void EnableAutomations()
    {
        using var context = OpenTenantContext();
        context.Company.Add(new TenantEntity.Company { Name = "Acme", AutomationsEnabled = true });
        context.SaveChanges();
    }

    private List<TenantEntity.AutomationRun> GetRuns(Guid ruleId)
    {
        using var context = OpenTenantContext();
        return context.AutomationRun.Where(x => x.AutomationRuleId == ruleId).ToList();
    }

    [Fact]
    public async Task Recipe_AutoRejectAfterNDays_DaysInStageAtLeastTriggerPlusMoveStageToRejected()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var rejectedStageId = stages.Single(id =>
        {
            using var c = OpenTenantContext();
            return c.PipelineStage.Single(x => x.Id == id).Kind == StageKindConstants.Rejected;
        });
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == ticketId).CurrentStageEnteredAt = DateTime.UtcNow.AddDays(-30);
            context.SaveChanges();
        }

        Guid ruleId;
        using (var context = OpenTenantContext())
        {
            var rule = new TenantEntity.AutomationRule
            {
                Name = "Auto-reject after 14 days",
                TriggerKind = AutomationTriggerKindConstants.DaysInStageAtLeast,
                TriggerDays = 14,
                IsActive = true,
            };
            context.AutomationRule.Add(rule);
            context.SaveChanges();
            context.AutomationAction.Add(new TenantEntity.AutomationAction
            {
                AutomationRuleId = rule.Id,
                ActionKind = AutomationActionKindConstants.MoveStage,
                Config = new TenantEntity.AutomationActionConfig { TargetStageId = rejectedStageId },
                Ordinal = 0,
            });
            context.SaveChanges();
            ruleId = rule.Id;
        }

        var trigger = GetAutomationTriggerService();
        await trigger.Fire(AutomationTriggerKindConstants.DaysInStageAtLeast, ticketId: ticketId);

        var run = Assert.Single(GetRuns(ruleId));
        Assert.True(run.ConditionPassed);
        var actionResult = Assert.Single(run.ActionResults);

        // Known limitation, flagged rather than silently worked around: AutomationActionConfig
        // (Section 4) has no OutcomeReasonId field, and TicketService.MoveStage requires one for
        // every Rejected-kind target (TIER0-CHUNK9-SPEC.md Section 0 Decision 2) -- a real,
        // human-authored "auto-reject" rule cannot supply one today, so the MoveStage action
        // itself fails at that gate every time, exactly the "not exempt from the same gates a
        // human-driven move already goes through" behavior Section 6's table describes, not a
        // bug in this test. The recipe's SHAPE (trigger + MoveStage action to a Rejected-kind
        // stage) is fully expressible and fires correctly, which is what this test asserts; a
        // future chunk adding an optional OutcomeReasonId to AutomationActionConfig would make
        // the action actually succeed.
        Assert.False(actionResult.Succeeded);
        Assert.Contains("OutcomeReasonId", actionResult.Error);

        using var assertContext = OpenTenantContext();
        Assert.Equal(stages[0], assertContext.Ticket.Single(x => x.Id == ticketId).CurrentStageId); // never moved
    }

    [Fact]
    public async Task Recipe_NudgeStalledCandidates_DaysInStageAtLeastTriggerPlusAddNote()
    {
        // No internal-notification action kind exists (TIER0-CHUNK17-SPEC.md Section 1
        // out-of-scope), so this recipe is expressed as a note-based nudge rather than a staff
        // notification -- flagged here per the spec's own instruction, not silently substituted.
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, candidateId) = SeedTicket(pipelineId, stages[1]);
        using (var context = OpenTenantContext())
        {
            context.Ticket.Single(x => x.Id == ticketId).CurrentStageEnteredAt = DateTime.UtcNow.AddDays(-10);
            context.SaveChanges();
        }

        Guid ruleId;
        using (var context = OpenTenantContext())
        {
            var rule = new TenantEntity.AutomationRule
            {
                Name = "Nudge stalled candidates",
                TriggerKind = AutomationTriggerKindConstants.DaysInStageAtLeast,
                TriggerDays = 7,
                IsActive = true,
            };
            context.AutomationRule.Add(rule);
            context.SaveChanges();
            context.AutomationAction.Add(new TenantEntity.AutomationAction
            {
                AutomationRuleId = rule.Id,
                ActionKind = AutomationActionKindConstants.AddNote,
                Config = new TenantEntity.AutomationActionConfig { Value = "Stalled 7+ days -- follow up." },
                Ordinal = 0,
            });
            context.SaveChanges();
            ruleId = rule.Id;
        }

        var trigger = GetAutomationTriggerService();
        await trigger.Fire(AutomationTriggerKindConstants.DaysInStageAtLeast, ticketId: ticketId);

        var run = Assert.Single(GetRuns(ruleId));
        Assert.True(Assert.Single(run.ActionResults).Succeeded);

        using var assertContext = OpenTenantContext();
        Assert.Single(assertContext.CandidateNote.Where(x => x.CandidateId == candidateId));
    }

    [Fact]
    public async Task Recipe_SendRejectionByReason_TicketEnteredStageScopedToRejectedPlusSendEmail()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);

        Guid emailTemplateId;
        Guid rejectedStageId;
        Guid outcomeReasonId;
        using (var context = OpenTenantContext())
        {
            var template = new TenantEntity.EmailTemplate { Name = "Rejection - not a fit", Subject = "Update on your application", Body = "Thanks for applying." };
            context.EmailTemplate.Add(template);
            rejectedStageId = context.PipelineStage.Single(x => x.PipelineId == pipelineId && x.Kind == StageKindConstants.Rejected).Id;
            var reason = new TenantEntity.OutcomeReason { Name = "Not a fit", StageKind = StageKindConstants.Rejected };
            context.OutcomeReason.Add(reason);
            context.SaveChanges();
            emailTemplateId = template.Id;
            outcomeReasonId = reason.Id;
        }

        Guid ruleId;
        using (var context = OpenTenantContext())
        {
            var rule = new TenantEntity.AutomationRule
            {
                Name = "Send rejection by reason",
                TriggerKind = AutomationTriggerKindConstants.TicketEnteredStage,
                TriggerStageId = rejectedStageId,
                IsActive = true,
            };
            context.AutomationRule.Add(rule);
            context.SaveChanges();
            context.AutomationAction.Add(new TenantEntity.AutomationAction
            {
                AutomationRuleId = rule.Id,
                ActionKind = AutomationActionKindConstants.SendEmail,
                Config = new TenantEntity.AutomationActionConfig { EmailTemplateId = emailTemplateId },
                Ordinal = 0,
            });
            context.SaveChanges();
            ruleId = rule.Id;
        }

        // A real recruiter-driven move -- exercises the Fire(TicketEnteredStage, ...) call site
        // inside TicketService.MoveStage, not a direct trigger.Fire(...) call.
        var ticketService = GetTicketService();
        await ticketService.MoveStage(ticketId, new MoveTicketStageModel { StageId = rejectedStageId, OutcomeReasonId = outcomeReasonId });

        var run = Assert.Single(GetRuns(ruleId));
        Assert.True(Assert.Single(run.ActionResults).Succeeded);

        using var assertContext = OpenTenantContext();
        Assert.Single(assertContext.TicketEmail.Where(x => x.TicketId == ticketId && x.EmailTemplateId == emailTemplateId));
    }

    [Fact]
    public async Task Recipe_NotifyReferrer_TicketEnteredStageScopedToHiredPlusNotifyReferrerAction()
    {
        EnableAutomations();
        var (pipelineId, stages) = SeededStages();
        var (ticketId, _, _) = SeedTicket(pipelineId, stages[0]);

        var hiredStageId = stages.Single(id =>
        {
            using var c = OpenTenantContext();
            return c.PipelineStage.Single(x => x.Id == id).Kind == StageKindConstants.Hired;
        });

        Guid ruleId;
        using (var context = OpenTenantContext())
        {
            var rule = new TenantEntity.AutomationRule
            {
                Name = "Notify referrer",
                TriggerKind = AutomationTriggerKindConstants.TicketEnteredStage,
                TriggerStageId = hiredStageId,
                IsActive = true,
            };
            context.AutomationRule.Add(rule);
            context.SaveChanges();
            context.AutomationAction.Add(new TenantEntity.AutomationAction
            {
                AutomationRuleId = rule.Id,
                ActionKind = AutomationActionKindConstants.NotifyReferrer,
                Config = new TenantEntity.AutomationActionConfig(),
                Ordinal = 0,
            });
            context.SaveChanges();
            ruleId = rule.Id;
        }

        var ticketService = GetTicketService();
        await ticketService.MoveStage(ticketId, new MoveTicketStageModel { StageId = hiredStageId });

        var run = Assert.Single(GetRuns(ruleId));
        Assert.True(run.ConditionPassed);
        var actionResult = Assert.Single(run.ActionResults);

        // The recipe is now expressible and fires end to end -- the action itself is a
        // documented stub (Section 0 Decision 12), not a real send, so Succeeded is false with a
        // clear "not implemented" Error rather than a crash or a silent success.
        Assert.Equal(AutomationActionKindConstants.NotifyReferrer, actionResult.ActionKind);
        Assert.False(actionResult.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(actionResult.Error));
    }
}
