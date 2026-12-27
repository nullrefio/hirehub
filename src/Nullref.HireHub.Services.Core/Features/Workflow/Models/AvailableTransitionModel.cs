namespace Nullref.HireHub.Services.Core.Features.Workflow.Models;

/// <summary>One row of TicketService.GetAvailableTransitions' response (TIER0-CHUNK16-SPEC.md
/// §7) — every reachable stage other than the ticket's current one, never silently omitted, with
/// enough information for a caller to grey out an unavailable one and show why. Response-only,
/// plain IModel (no AbstractValidatableModel/IValidatableObject) — same reasoning
/// PublicTicketStatusModel/GhostedTicketModel already use for a model that is never bound as
/// input.</summary>
public class AvailableTransitionModel : IModel
{
    [Required]
    public Guid StageId { get; set; }
    [Required]
    public string StageName { get; set; } = string.Empty;

    /// <summary>Null when no StageTransition is configured for this (pipeline, from, to) pair —
    /// the move is then unconditionally available, the same "no configuration means no
    /// restriction" default MoveStage itself applies.</summary>
    public Guid? StageTransitionId { get; set; }

    public string? TransitionName { get; set; }

    [Required]
    public bool IsAvailable { get; set; }

    public List<string> DisabledReasons { get; set; } = [];
}
