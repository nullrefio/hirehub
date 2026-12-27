using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Candidate.Models;
using Nullref.HireHub.Services.Core.Features.Candidate.Services;
using Nullref.HireHub.Services.Core.Features.Chat.Services;
using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.StaffAction.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;

namespace Nullref.HireHub.Services.Core.Features.Automation.Services;

/// <summary>
/// Runs an AutomationRule's ordered AutomationAction rows (TIER0-CHUNK17-SPEC.md Step 4/Section
/// 6), Ordinal-first, best-effort -- the same never-throws, per-action try/catch shape
/// ITransitionEffectExecutionService.Execute already established (Chunk 16 Section 7): one
/// action's failure is logged and recorded, never stopping a later-Ordinal action in the same
/// rule from running, and never thrown out to IAutomationTriggerService.Fire.
///
/// Resolves ITicketService/ICandidateService lazily via IServiceProvider rather than taking them
/// as direct constructor dependencies: the MoveStage/AddTag actions (below) call back into
/// TicketService.MoveStage/CandidateService.AddTag (Section 6), and both of those services now
/// also depend on IAutomationTriggerService (the four Fire(...) call sites, Section 5) --
/// constructor-injecting ITicketService/ICandidateService here directly would close a real
/// circular dependency (TicketService -> IAutomationTriggerService ->
/// IAutomationActionExecutionService -> ITicketService, and the same shape for CandidateService)
/// that a standard DI container cannot construct. Resolving them from IServiceProvider only at
/// the point a MoveStage/AddTag action actually runs breaks the cycle without changing what
/// either underlying service call does or how it's attributed.
/// </summary>
public interface IAutomationActionExecutionService
{
    /// <summary>Runs every AutomationAction for automationRuleId, in Ordinal order, against the
    /// ticket/candidate the trigger fired for. Never throws -- a per-action failure is caught,
    /// logged, and recorded on that action's own AutomationRunActionResult.</summary>
    Task<List<TenantDataContext.Entity.AutomationRunActionResult>> Execute(
        Guid automationRuleId, Guid? ticketId, Guid? candidateId, bool isAutomationOriginated);
}

[ScopedLifetime]
public class AutomationActionExecutionService(
    IServiceConfiguration serviceConfiguration,
    ITicketEmailService ticketEmailService,
    IServiceProvider serviceProvider)
    : ServiceBase(serviceConfiguration), IAutomationActionExecutionService
{
    /// <summary>TIER0-CHUNK17-SPEC.md Section 0 Decision 9 -- the rule's execution runs as a
    /// fixed system actor, never the rule author's own identity (AutomationRule.CreatedBy/
    /// ModifiedBy already record that separately, via AuditableEntityBase). Guid.Empty, the same
    /// "no human caller" sentinel CONVENTIONS.md documents elsewhere (TenantSeedDataService's
    /// own seed-time writes).</summary>
    public static readonly Guid SystemActorUserId = Guid.Empty;

    public async Task<List<TenantDataContext.Entity.AutomationRunActionResult>> Execute(
        Guid automationRuleId, Guid? ticketId, Guid? candidateId, bool isAutomationOriginated)
    {
        var actions = await TenantContext.AutomationAction.AsNoTracking()
            .Where(x => x.AutomationRuleId == automationRuleId)
            .OrderBy(x => x.Ordinal)
            .ToListAsync();

        var results = new List<TenantDataContext.Entity.AutomationRunActionResult>();

        foreach (var action in actions)
        {
            try
            {
                await ExecuteOne(action, ticketId, candidateId);
                results.Add(new TenantDataContext.Entity.AutomationRunActionResult { ActionKind = action.ActionKind, Succeeded = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "AutomationActionExecutionService.Execute: action {ActionId} ({ActionKind}) on AutomationRule {AutomationRuleId} failed for ticket {TicketId}/candidate {CandidateId}.",
                    action.Id, action.ActionKind, automationRuleId, ticketId, candidateId);

                results.Add(new TenantDataContext.Entity.AutomationRunActionResult { ActionKind = action.ActionKind, Succeeded = false, Error = ex.Message });
            }
        }

        return results;
    }

    private async Task ExecuteOne(TenantDataContext.Entity.AutomationAction action, Guid? ticketId, Guid? candidateId)
    {
        switch (action.ActionKind)
        {
            case AutomationActionKindConstants.SendEmail:
                if (ticketId == null)
                    throw new InvalidOperationException("No ticket to email.");
                await ticketEmailService.Send(ticketId.Value, new SendTicketEmailModel { EmailTemplateId = action.Config.EmailTemplateId });
                break;

            case AutomationActionKindConstants.SetCustomField:
                if (ticketId == null)
                    throw new InvalidOperationException("No ticket to set a custom field on.");
                await ApplySetCustomField(ticketId.Value, action.Config);
                break;

            case AutomationActionKindConstants.AddNote:
                await ApplyAddNote(ticketId, candidateId, action.Config.Value);
                break;

            case AutomationActionKindConstants.AddTag:
                {
                    var resolvedCandidateId = await ResolveCandidateId(ticketId, candidateId);
                    var candidateService = serviceProvider.GetRequiredService<ICandidateService>();
                    await candidateService.AddTag(resolvedCandidateId, new AddCandidateTagModel { Tag = action.Config.Value ?? string.Empty });
                    break;
                }

            case AutomationActionKindConstants.MoveStage:
                {
                    if (ticketId == null)
                        throw new InvalidOperationException("No ticket to move.");
                    var targetStageId = action.Config.TargetStageId
                        ?? throw new InvalidOperationException("MoveStage action has no TargetStageId configured.");
                    var ticketService = serviceProvider.GetRequiredService<ITicketService>();
                    // Section 0 Decisions 9/13 -- system actor, and isAutomationOriginated: true
                    // so the Fire(TicketEnteredStage, ...) call inside MoveStage no-ops rather
                    // than re-triggering. A rule-evaluation failure here (a Chunk 16
                    // Validator-phase rule, an Opening/OutcomeReason gate) surfaces as an
                    // ordinary exception, caught by Execute's own try/catch like any other
                    // action failure -- an automated move is not exempt from the same gates a
                    // human-driven one already goes through.
                    await ticketService.MoveStage(ticketId.Value, new MoveTicketStageModel
                    {
                        StageId = targetStageId,
                        IsAutomationOriginated = true,
                    });
                    break;
                }

            case AutomationActionKindConstants.EmailHiringManagerForReview:
                {
                    if (ticketId == null)
                        throw new InvalidOperationException("No ticket to send for review.");
                    // Chunk 51. Resolved lazily like the two services above: the notifier and the token service sit
                    // behind TicketService in the dependency graph. Sends nothing (and records success) when the job has no
                    // Hiring Manager or PublicSiteBaseUrl is not configured; the notifier logs why.
                    await serviceProvider.GetRequiredService<IStaffActionNotifier>().NotifyHiringManagersForReview(ticketId.Value);
                    break;
                }

            case AutomationActionKindConstants.PostToChat:
                {
                    if (ticketId == null)
                        throw new InvalidOperationException("No ticket to post about.");
                    var channelId = action.Config.ChatChannelId
                        ?? throw new InvalidOperationException("PostToChat action has no ChatChannelId configured.");
                    // Chunk 50b. Only queues the post (the chat worker delivers it); resolved lazily like the services above.
                    // A refusal (unknown or switched-off channel, confidential job, no worker) is recorded as a failed action.
                    var notifier = serviceProvider.GetService<IChatNotifier>()
                        ?? throw new InvalidOperationException("Chat notifications are not available.");
                    var refused = await notifier.PostToChannel(channelId, ticketId.Value, action.Config.Value);
                    if (refused != null)
                        throw new InvalidOperationException(refused);
                    break;
                }

            case AutomationActionKindConstants.NotifyReferrer:
                // Section 0 Decision 12 / Section 1 out-of-scope -- documented stub. No internal
                // staff-notification mechanism (email-to-UserAccount, in-app notification,
                // anything) exists anywhere in this codebase yet (confirmed by grep). Caught by
                // Execute's own try/catch, recorded as Succeeded = false with this message --
                // never a crash, and never a silent success that pretends a notification went
                // out.
                throw new NotImplementedException(
                    "NotifyReferrer: no internal staff-notification mechanism exists in this codebase yet " +
                    "(TIER0-CHUNK17-SPEC.md's own out-of-scope section). This action kind is a documented " +
                    "stub for a future chunk to implement the real send to Candidate.ReferredByUserId.");

            default:
                throw new ArgumentOutOfRangeException(nameof(action), action.ActionKind, "Unrecognised AutomationActionKindConstants.");
        }
    }

    /// <summary>Mirrors TransitionEffectExecutionService.ApplySetCustomField's own partial-
    /// upsert semantics exactly (TIER0-CHUNK1-SPEC.md Section 7) -- not a second custom-field
    /// write path, reproduced here for the same reason that method documents on itself: that
    /// helper is private to TicketService and this action has no other ticket-mutating entry
    /// point to call through.</summary>
    private async Task ApplySetCustomField(Guid ticketId, TenantDataContext.Entity.AutomationActionConfig config)
    {
        if (config.CustomFieldId == null)
            throw new InvalidOperationException("SetCustomField action has no CustomFieldId configured.");

        var ticket = await TenantContext.Ticket
            .FirstOrDefaultAsync(x => x.Id == ticketId)
            .ThrowIfNotFoundAsync(nameof(ApplySetCustomField));

        var merged = new Dictionary<Guid, string?>(ticket.CustomFieldValues)
        {
            [config.CustomFieldId.Value] = string.IsNullOrEmpty(config.Value) ? null : config.Value,
        };
        ticket.CustomFieldValues = merged;

        await TenantContext.SaveChangesAsync();
    }

    /// <summary>Writes a plain CandidateNote (TIER0-CHUNK8-SPEC.md), attributed to the system
    /// actor (Section 0 Decision 9) rather than through CandidateService.AddNote (which always
    /// attributes to whatever human happens to be signed in for the current request/call -- the
    /// wrong actor for a rule-driven note). CandidateId resolved from the ticket when the firing
    /// has one, otherwise the firing's own CandidateId directly (Section 6) -- the one action
    /// kind that works for every trigger kind, including the two candidate-only ones.</summary>
    private async Task ApplyAddNote(Guid? ticketId, Guid? candidateId, string? note)
    {
        var resolvedCandidateId = await ResolveCandidateId(ticketId, candidateId);

        TenantContext.CandidateNote.Add(new TenantDataContext.Entity.CandidateNote
        {
            CandidateId = resolvedCandidateId,
            AuthorUserId = SystemActorUserId,
            Body = note ?? string.Empty,
        });
        await TenantContext.SaveChangesAsync();
    }

    /// <summary>Resolves the CandidateId a candidate-facing action (AddNote/AddTag) should act
    /// on -- from the ticket when the firing has one, otherwise the firing's own CandidateId
    /// directly (TIER0-CHUNK17-SPEC.md Section 6).</summary>
    private async Task<Guid> ResolveCandidateId(Guid? ticketId, Guid? candidateId)
    {
        if (candidateId != null) return candidateId.Value;

        if (ticketId != null)
        {
            var resolved = await TenantContext.Ticket.AsNoTracking()
                .Where(x => x.Id == ticketId.Value)
                .Select(x => (Guid?)x.CandidateId)
                .FirstOrDefaultAsync();
            if (resolved != null) return resolved.Value;
        }

        throw new InvalidOperationException("Unable to resolve a CandidateId for this action.");
    }
}
