using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Assignment.Services;
using Nullref.HireHub.Services.Core.Features.Email.Models;
using Nullref.HireHub.Services.Core.Features.Email.Services;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Services;
using Nullref.HireHub.Services.Core.Features.Workflow.Models;

namespace Nullref.HireHub.Services.Core.Features.Workflow.Services;

public interface ITransitionEffectExecutionService
{
    /// <summary>Runs every effect on the given StageTransition, in Ordinal order, against the
    /// just-completed move. Best-effort per TIER0-CHUNK16-SPEC.md §0 Decision 10 — never throws;
    /// failures are logged and returned for the caller to optionally surface, not to react to.</summary>
    /// <param name="submittal">Chunk 58a: what the move dialog supplied for a CreateSubmittal effect (contact, note, presented rates); null for moves that supplied none.</param>
    Task<ListItemsModel<EffectExecutionResultModel>> Execute(Guid stageTransitionId, Guid ticketId, Guid transitionRowId, Guid actorUserId, SubmittalDetailsModel? submittal = null);
}

/// <summary>
/// The in-scope EffectKindConstants actions (TIER0-CHUNK16-SPEC.md §6; CreateAssignment added in Chunk 54a, CreateSubmittal in Chunk 58a), run after
/// MoveStage's own SaveChangesAsync has already committed the transition (§0 Decision 10) — a
/// failing effect is logged and skipped, never rolling back or blocking the already-committed
/// move, the same "moved but email failed" partial-failure principle BulkMoveStage's optional
/// template send already established.
/// </summary>
[ScopedLifetime]
public class TransitionEffectExecutionService(
    IServiceConfiguration serviceConfiguration,
    ITicketEmailService ticketEmailService,
    IAssignmentService assignmentService,
    ISubmittalService? submittalService)
    : ServiceBase(serviceConfiguration), ITransitionEffectExecutionService
{
    /// <summary>Without a submittal service (older call sites): a CreateSubmittal effect then fails (logged, never blocks the move).</summary>
    public TransitionEffectExecutionService(IServiceConfiguration serviceConfiguration, ITicketEmailService ticketEmailService, IAssignmentService assignmentService)
        : this(serviceConfiguration, ticketEmailService, assignmentService, null)
    {
    }

    public async Task<ListItemsModel<EffectExecutionResultModel>> Execute(Guid stageTransitionId, Guid ticketId, Guid transitionRowId, Guid actorUserId, SubmittalDetailsModel? submittal = null)
    {
        var effects = await TenantContext.TransitionEffect.AsNoTracking()
            .Where(x => x.StageTransitionId == stageTransitionId)
            .OrderBy(x => x.Ordinal)
            .ToListAsync();

        var results = new List<EffectExecutionResultModel>();

        foreach (var effect in effects)
        {
            try
            {
                await ExecuteOne(effect, ticketId, transitionRowId, actorUserId, submittal);
                results.Add(new EffectExecutionResultModel { EffectKind = effect.EffectKind, Succeeded = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "TransitionEffectExecutionService.Execute: effect {EffectId} ({EffectKind}) on StageTransition {StageTransitionId} failed for ticket {TicketId}.",
                    effect.Id, effect.EffectKind, stageTransitionId, ticketId);

                results.Add(new EffectExecutionResultModel { EffectKind = effect.EffectKind, Succeeded = false, Error = ex.Message });
            }
        }

        return new ListItemsModel<EffectExecutionResultModel> { Items = results };
    }

    private async Task ExecuteOne(TenantDataContext.Entity.TransitionEffect effect, Guid ticketId, Guid transitionRowId, Guid actorUserId, SubmittalDetailsModel? submittal)
    {
        switch (effect.EffectKind)
        {
            case EffectKindConstants.SendEmail:
                // The exact mechanism BulkMoveStage's optional EmailTemplateId already uses — no
                // new email-sending code.
                await ticketEmailService.Send(ticketId, new SendTicketEmailModel { EmailTemplateId = effect.Config.EmailTemplateId });
                break;

            case EffectKindConstants.SetCustomField:
                await ApplySetCustomField(ticketId, effect.Config);
                break;

            case EffectKindConstants.AddNote:
                await ApplyAddNote(transitionRowId, effect.Config.Value);
                break;

            case EffectKindConstants.CreateAssignment:
                // Chunk 54a: idempotent per ticket, and a job without a start date or duration simply gets none (staff record it by hand).
                await assignmentService.CreateFromHire(ticketId);
                break;

            case EffectKindConstants.CreateSubmittal:
                // Chunk 58a: one submittal per run of this effect, i.e. per move into the Submitted-to-client stage. A move that skipped the stage never ran it.
                if (submittalService == null)
                    throw new InvalidOperationException("CreateSubmittal needs an ISubmittalService.");
                await submittalService.CreateFromMove(ticketId, actorUserId, submittal);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(effect), effect.EffectKind, "Unrecognised EffectKindConstants.");
        }
    }

    /// <summary>Through the ticket's existing partial-upsert semantics (TIER0-CHUNK1-SPEC.md §7):
    /// untouched fields stay untouched, an empty value clears rather than removing the key. Not a
    /// second custom-field write path — the same rule TicketService.ApplyCustomFieldValues
    /// documents on its own private helper, reproduced here because that helper is private to
    /// TicketService and this effect has no other ticket-mutating entry point to call through.</summary>
    private async Task ApplySetCustomField(Guid ticketId, TenantDataContext.Entity.TransitionEffectConfig config)
    {
        if (config.CustomFieldId == null)
            throw new InvalidOperationException("SetCustomField effect has no CustomFieldId configured.");

        var ticket = await TenantContext.Ticket
            .FirstOrDefaultAsync(x => x.Id == ticketId)
            .ThrowIfNotFoundAsync(nameof(ApplySetCustomField));

        // Dictionary replaced rather than mutated in place — EF change tracking on a converted
        // jsonb column compares snapshots, and mutating the existing instance is the classic way
        // to have an edit silently not persist (TicketService.ApplyCustomFieldValues's own note).
        var merged = new Dictionary<Guid, string?>(ticket.CustomFieldValues)
        {
            [config.CustomFieldId.Value] = string.IsNullOrEmpty(config.Value) ? null : config.Value,
        };
        ticket.CustomFieldValues = merged;

        await TenantContext.SaveChangesAsync();
    }

    /// <summary>Sets Note on the just-written TicketStageTransition row for this move (by Id,
    /// captured by MoveStage before this effect step) — a second, small update to that same row
    /// rather than a new entity, the automated-move equivalent of a manual move's model.Note.</summary>
    private async Task ApplyAddNote(Guid transitionRowId, string? note)
    {
        var transition = await TenantContext.TicketStageTransition
            .FirstOrDefaultAsync(x => x.Id == transitionRowId)
            .ThrowIfNotFoundAsync(nameof(ApplyAddNote));

        transition.Note = note;
        await TenantContext.SaveChangesAsync();
    }
}
