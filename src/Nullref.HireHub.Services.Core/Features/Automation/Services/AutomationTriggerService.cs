using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Automation.Utilities;
using Nullref.HireHub.Services.Core.Features.SavedView.Utilities;
using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using Nullref.HireHub.Services.Core.Filtering;

namespace Nullref.HireHub.Services.Core.Features.Automation.Services;

/// <summary>
/// Fires every active AutomationRule matching an event (TIER0-CHUNK17-SPEC.md Step 3/Section 5).
/// Rather than a generic event bus (no MediatR/IEventPublisher/domain-event pattern exists
/// anywhere in this codebase -- Section 0 Decision 5), the four event-based trigger call sites
/// (TicketService.Create/MoveStage, CandidateService.Create/AddTag) each call this Fire method
/// explicitly, after their own SaveChangesAsync -- the exact pattern Chunk 16 used to wire
/// effect execution into MoveStage. A fifth, time-based call site (DaysInStageAtLeast, from the
/// polling background service) is added in a later session (Session 4 of this chunk).
///
/// Never throws out to its caller -- a firing failure is logged and swallowed here, the same
/// "never block the thing that happened" principle Chunk 16's effects already established for a
/// stage move: the ticket move / candidate create / tag apply that triggered this Fire call must
/// never be undone or blocked by a downstream automation failure.
/// </summary>
public interface IAutomationTriggerService
{
    /// <summary>
    /// Fires every active AutomationRule matching (kind, and -- for TicketEnteredStage --
    /// either TriggerStageId == stageId or TriggerStageId == null) whose optional JobId scope
    /// matches the ticket's job (or is null; a candidate-only firing with no ticket can only
    /// ever match a tenant-wide, JobId == null rule, since Candidate itself carries no JobId).
    ///
    /// No-ops immediately when isAutomationOriginated is true (Section 0 Decision 13 -- a
    /// MoveStage action's own internal Fire(TicketEnteredStage, ...) call must never
    /// re-trigger), and again when Company.AutomationsEnabled is false (Section 0 Decision 15b)
    /// -- every existing/newly-provisioned tenant sees zero automation behavior until it opts
    /// in.
    ///
    /// Evaluates each matching rule's optional Condition (if set) via ITicketFilterEvaluator
    /// against the single ticket the trigger fired for; on a pass, hands off to
    /// IAutomationActionExecutionService and writes one AutomationRun row either way (whether
    /// the condition passed or not) so "why didn't this fire" is answerable from the audit log,
    /// not just "why did it."
    /// </summary>
    Task Fire(
        AutomationTriggerKindConstants kind,
        Guid? ticketId = null,
        Guid? candidateId = null,
        Guid? stageId = null,
        bool isAutomationOriginated = false);
}

[ScopedLifetime]
public class AutomationTriggerService(
    IServiceConfiguration serviceConfiguration,
    ITicketFilterEvaluator filterEvaluator,
    IAutomationActionExecutionService actionExecutionService)
    : ServiceBase(serviceConfiguration), IAutomationTriggerService
{
    /// <summary>TIER0-CHUNK17-SPEC.md Section 0 Decision 15a -- a hard cap on how many tickets a
    /// single rule evaluation pass (one trigger firing, or one poll tick for one rule) may act
    /// on. Only meaningfully bindable for DaysInStageAtLeast: every event-based trigger kind
    /// (TicketEnteredStage/TicketCreated/CandidateCreated/TagApplied) fires for exactly the one
    /// ticket/candidate whose event just happened, so the eligible-ticket count this cap
    /// compares against is always 1 for those kinds and never trips.</summary>
    public const int AutomationBatchMaxItems = 100;

    /// <summary>The AutomationRun.Error text written when Section 0 Decision 15a's cap is
    /// exceeded -- exact wording per TIER0-CHUNK17-SPEC.md Section 0 Decision 15a.</summary>
    public const string BatchCapExceededError = "batch exceeds the per-run limit; rule needs review";

    public async Task Fire(
        AutomationTriggerKindConstants kind,
        Guid? ticketId = null,
        Guid? candidateId = null,
        Guid? stageId = null,
        bool isAutomationOriginated = false)
    {
        // Section 0 Decision 13 -- checked first, before even the kill switch, so an
        // automation-caused move never re-enters this method's own logic at all.
        if (isAutomationOriginated) return;

        try
        {
            var company = await TenantContext.Company.AsNoTracking().FirstOrDefaultAsync();
            if (company?.AutomationsEnabled != true) return;

            TenantDataContext.Entity.Ticket? ticket = null;
            Guid? jobId = null;
            if (ticketId != null)
            {
                ticket = await TenantContext.Ticket.AsNoTracking().FirstOrDefaultAsync(x => x.Id == ticketId.Value);
                jobId = ticket?.JobId;
            }

            // Chunk 46e (owner decision 2026-09-29, INTEGRATION-API-SPEC.md Q1): NO automation fires, for any trigger kind,
            // for an application an integration client submitted (Ticket.IntegrationClientId) or, on a candidate-only
            // trigger (TagApplied), for a candidate linked to an integration client (ExternalReference): the board may
            // already be emailing the person, and an automation could email them twice. Kept in this one place so every
            // caller (ticket moves, tags, the time-based poll) is covered. Lift it here when the owner reverses the decision.
            if (ticket?.IntegrationClientId != null)
                return;

            if (ticketId == null && candidateId != null
                && await TenantContext.ExternalReference.AsNoTracking()
                    .AnyAsync(x => x.EntityType == ExternalEntityTypeConstants.Candidate && x.LocalId == candidateId.Value))
                return;

            var rules = await TenantContext.AutomationRule.AsNoTracking()
                .Where(x => x.IsActive && x.TriggerKind == kind)
                // Section 0 Decision 11 -- tenant-wide by default; JobId narrows to one job. A
                // candidate-only firing (ticketId null, so jobId stays null) can only ever match
                // a tenant-wide (JobId == null) rule -- Candidate itself carries no JobId to
                // compare a job-scoped rule against.
                .Where(x => x.JobId == null || x.JobId == jobId)
                .ToListAsync();

            if (kind == AutomationTriggerKindConstants.TicketEnteredStage)
            {
                rules = rules.Where(x => x.TriggerStageId == null || x.TriggerStageId == stageId).ToList();
            }

            foreach (var rule in rules)
            {
                await FireOne(rule, kind, ticketId, candidateId, ticket);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "AutomationTriggerService.Fire: unexpected failure for trigger {Kind}, ticket {TicketId}, candidate {CandidateId}.",
                kind, ticketId, candidateId);
        }
    }

    private async Task FireOne(
        TenantDataContext.Entity.AutomationRule rule,
        AutomationTriggerKindConstants kind,
        Guid? ticketId,
        Guid? candidateId,
        TenantDataContext.Entity.Ticket? ticket)
    {
        // Section 0 Decision 7 -- DaysInStageAtLeast only: a periodic poll must not re-fire
        // against a ticket that hasn't moved since it last fired for this rule. TriggeredAt is
        // the dedupe key; a ticket that later re-enters the same stage gets a fresh
        // CurrentStageEnteredAt and can fire again.
        if (kind == AutomationTriggerKindConstants.DaysInStageAtLeast && ticketId != null && ticket != null)
        {
            var alreadyFired = await TenantContext.AutomationRun.AsNoTracking()
                .AnyAsync(x => x.AutomationRuleId == rule.Id
                    && x.TicketId == ticketId.Value
                    && x.TriggeredAt >= ticket.CurrentStageEnteredAt);
            if (alreadyFired) return;
        }

        // Chunk 54c -- AssignmentEndingInDays fires once per (rule, ticket): any earlier run of this rule
        // for the hired ticket, whether its condition passed, failed or hit the cap below, is the answer.
        // (An extension that later brings the end date back inside the window does not fire it again.)
        if (kind == AutomationTriggerKindConstants.AssignmentEndingInDays && ticketId != null)
        {
            var alreadyFired = await TenantContext.AutomationRun.AsNoTracking()
                .AnyAsync(x => x.AutomationRuleId == rule.Id && x.TicketId == ticketId.Value);
            if (alreadyFired) return;
        }

        // Chunk 58b -- SubmittalAwaitingFeedback fires once per (rule, submittal): a run of this rule for the ticket at or after the moment its newest waiting submittal was sent is the answer, whether the
        // condition passed, failed or hit the cap below. A resubmission is a new submittal, so it can fire again. Nothing waiting any more (the client answered, or it was withdrawn) fires nothing.
        if (kind == AutomationTriggerKindConstants.SubmittalAwaitingFeedback && ticketId != null)
        {
            var sentAt = await SubmittalAwaitingTrigger.LatestWaitingSentAt(TenantContext, ticketId.Value);
            if (sentAt == null) return;

            var alreadyFired = await TenantContext.AutomationRun.AsNoTracking()
                .AnyAsync(x => x.AutomationRuleId == rule.Id && x.TicketId == ticketId.Value && x.TriggeredAt >= sentAt.Value);
            if (alreadyFired) return;
        }

        // Section 0 Decision 15a -- see AutomationBatchMaxItems' own doc comment for why this
        // only meaningfully binds for the three time-based kinds (Chunk 54c added the second, Chunk 58b the third).
        if ((kind is AutomationTriggerKindConstants.DaysInStageAtLeast or AutomationTriggerKindConstants.AssignmentEndingInDays && rule.TriggerDays != null)
            || kind == AutomationTriggerKindConstants.SubmittalAwaitingFeedback)
        {
            int eligibleCount;
            if (kind == AutomationTriggerKindConstants.SubmittalAwaitingFeedback)
            {
                eligibleCount = await SubmittalAwaitingTrigger.EligibleTicketIds(TenantContext, await SubmittalQueries.FeedbackHours(TenantContext), rule.JobId, DateTime.UtcNow).CountAsync();
            }
            else if (kind == AutomationTriggerKindConstants.AssignmentEndingInDays)
            {
                eligibleCount = await AssignmentEndingTrigger.EligibleTicketIds(TenantContext, rule.TriggerDays.Value, rule.JobId, DateOnly.FromDateTime(DateTime.UtcNow)).CountAsync();
            }
            else
            {
                var thresholdUtc = DateTime.UtcNow.AddDays(-rule.TriggerDays.Value);
                eligibleCount = await TenantContext.Ticket.AsNoTracking()
                    .Where(x => x.CurrentStageEnteredAt <= thresholdUtc)
                    .Where(x => rule.JobId == null || x.JobId == rule.JobId)
                    .CountAsync();
            }

            if (eligibleCount > AutomationBatchMaxItems)
            {
                TenantContext.AutomationRun.Add(new TenantDataContext.Entity.AutomationRun
                {
                    AutomationRuleId = rule.Id,
                    TicketId = ticketId,
                    CandidateId = candidateId,
                    TriggerKind = kind,
                    TriggeredAt = DateTime.UtcNow,
                    ConditionPassed = false,
                    ActionResults = [],
                    Error = BatchCapExceededError,
                });
                await TenantContext.SaveChangesAsync();
                return;
            }
        }

        var conditionPassed = true;
        if (rule.Condition != null)
        {
            if (ticketId == null)
            {
                // A candidate-only firing (CandidateCreated/TagApplied) has no Ticket to
                // evaluate a Ticket-subject condition against. Rather than throw (which Fire's
                // own doc comment promises never to let escape), a configured Condition on a
                // candidate-only rule simply never passes -- a rule author who wants a
                // candidate-only trigger to always fire should leave Condition unset.
                conditionPassed = false;
            }
            else
            {
                var conditionModel = rule.Condition.ToModel();
                var matches = await filterEvaluator.Apply(
                    TenantContext.Ticket.Where(x => x.Id == ticketId.Value),
                    conditionModel,
                    TenantContext);
                conditionPassed = await matches.AnyAsync();
            }
        }

        List<TenantDataContext.Entity.AutomationRunActionResult> actionResults = [];
        if (conditionPassed)
        {
            actionResults = await actionExecutionService.Execute(rule.Id, ticketId, candidateId, isAutomationOriginated: false);
        }

        TenantContext.AutomationRun.Add(new TenantDataContext.Entity.AutomationRun
        {
            AutomationRuleId = rule.Id,
            TicketId = ticketId,
            CandidateId = candidateId,
            TriggerKind = kind,
            TriggeredAt = DateTime.UtcNow,
            ConditionPassed = conditionPassed,
            ActionResults = actionResults,
        });
        await TenantContext.SaveChangesAsync();
    }
}
