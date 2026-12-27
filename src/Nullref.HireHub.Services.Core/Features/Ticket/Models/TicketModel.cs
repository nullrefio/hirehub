using Nullref.HireHub.Services.Core.Features.Submittal.Models;

namespace Nullref.HireHub.Services.Core.Features.Ticket.Models;

public class TicketModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Title { get; set; } = string.Empty;
    [Required]
    public Guid CandidateId { get; set; }
    [Required]
    public Guid JobId { get; set; }

    /// <summary>The board column — a PipelineStage row, not an enum.</summary>
    [Required]
    public Guid CurrentStageId { get; set; }

    /// <summary>When the ticket entered its current stage. The board colours cards by the age
    /// of this value against the stage's TargetDays.</summary>
    [Required]
    public DateTime CurrentStageEnteredAt { get; set; }

    public Guid? AssignedToUserId { get; set; }

    /// <summary>Custom field values keyed by CustomField.Id.</summary>
    public Dictionary<Guid, string?> CustomFieldValues { get; set; } = [];

    /// <summary>Set exactly once, only by AnonymousApplicationService.Submit, when a Tier-2
    /// duplicate/velocity/phone-reuse heuristic crossed a configured threshold for this
    /// submission (TIER0-CHUNK22-SPEC.md §0 Decision 15). Purely informational — a recruiter who
    /// can already see this ticket sees this the same as any other card detail; no new
    /// permission gates it.</summary>
    [Required]
    public bool IntegrityFlagged { get; set; }

    /// <summary>Human-readable reason, e.g. "5 applications from this IP address in the last 60
    /// minutes." Null when IntegrityFlagged is false.</summary>
    public string? IntegrityFlagReason { get; set; }

    /// <summary>Where the application came from: "Career Site" for the public apply, the integration client's source label
    /// (optionally " / {sub-source}") for an application a job board or third-party site submitted through the IntegrationApi
    /// (Chunk 46e). Null for a ticket a recruiter created and for tickets that predate the column.</summary>
    public string? Source { get; set; }

    /// <summary>The integration client that submitted this application; null for every other ticket.</summary>
    public Guid? IntegrationClientId { get; set; }

    /// <summary>The name of <see cref="IntegrationClientId"/>'s client, for "Submitted via {name}" in the staff UI.</summary>
    public string? IntegrationClientName { get; set; }

    /// <summary>What the client's own application form collected (Chunk 46e). Read-only: only the IntegrationApi writes it.</summary>
    public TicketExternalSubmissionModel? ExternalSubmission { get; set; }

    /// <summary>Why the card is blocked (Chunk 52c); null means it is not blocked. Set only by POST tickets/{id}/block and cleared by
    /// DELETE tickets/{id}/block. A stage move leaves it as it is.</summary>
    public string? BlockedReason { get; set; }

    /// <summary>When it was marked blocked; null when not blocked.</summary>
    public DateTime? BlockedAt { get; set; }

    /// <summary>Who marked it blocked; null when not blocked.</summary>
    public Guid? BlockedByUserId { get; set; }
}

/// <summary>The body of POST tickets/{id}/block (Chunk 52c): the reason the card is stuck, 3 to 280 characters after trimming.</summary>
public class BlockTicketModel : AbstractValidatableModel, IModel
{
    public const int MinReasonLength = 3;
    public const int MaxReasonLength = 280;

    [Required]
    public string Reason { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        var length = Reason?.Trim().Length ?? 0;
        if (length < MinReasonLength || length > MaxReasonLength)
            yield return new ValidationResult($"Reason must be {MinReasonLength} to {MaxReasonLength} characters.", [nameof(Reason)]);
    }
}

/// <summary>What an integration client's own application form collected: shown read-only on the ticket as
/// "Submitted via {client}" (Chunk 46e, INTEGRATION-API-SPEC.md 5.5).</summary>
public class TicketExternalSubmissionModel : IModel
{
    public string? CoverLetter { get; set; }

    [Required]
    public List<TicketExternalAnswerModel> SupplementalAnswers { get; set; } = [];

    /// <summary>When the candidate submitted it on the client's site.</summary>
    [Required]
    public DateTime SubmittedAt { get; set; }
}

/// <summary>One question and answer from the integration client's own form.</summary>
public class TicketExternalAnswerModel : IModel
{
    [Required]
    public string Question { get; set; } = string.Empty;

    [Required]
    public string Answer { get; set; } = string.Empty;
}

public class CreateTicketModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Title { get; set; } = string.Empty;
    [Required]
    public Guid CandidateId { get; set; }
    [Required]
    public Guid JobId { get; set; }
    public Guid? AssignedToUserId { get; set; }
    public Dictionary<Guid, string?> CustomFieldValues { get; set; } = [];
}

/// <summary>Full-card edit (title/assignment/custom field values) — does NOT move the ticket
/// between stages; use MoveTicketStageModel for that, the dedicated single-purpose kanban
/// drag-and-drop operation that writes history.</summary>
public class UpdateTicketModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Title { get; set; } = string.Empty;
    public Guid? AssignedToUserId { get; set; }
    public Dictionary<Guid, string?> CustomFieldValues { get; set; } = [];
}

public class MoveTicketStageModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid StageId { get; set; }

    public string? Note { get; set; }

    /// <summary>Which Opening this move fills, when the target stage is Hired-kind
    /// (TIER0-CHUNK4-SPEC.md §0/§5). Required when the tenant's Company.RequireOpeningsForHires
    /// is true; optional (best-effort attribution) otherwise. Ignored on any non-Hired-kind
    /// move.</summary>
    public Guid? OpeningId { get; set; }

    /// <summary>Required entering a Rejected-kind stage; optional entering a Withdrawn-kind
    /// stage; must be null on any other target (TIER0-CHUNK9-SPEC.md §0 Decision 2). Must
    /// reference an OutcomeReason whose own StageKind matches the target stage's Kind.</summary>
    public Guid? OutcomeReasonId { get; set; }

    /// <summary>Chunk 58a: for a move into a Submitted-to-client stage, who the candidate is sent to (a client contact), a note and, with ViewRates, the rates presented. Optional: without it the
    /// submittal goes to the facility's primary contact. Ignored for any other target. A contact that does not exist, is retired or belongs to another client is 422; rates without ViewRates are 403.</summary>
    public SubmittalDetailsModel? Submittal { get; set; }

    /// <summary>Never client-settable via the public API: the controller always leaves this false
    /// (the default) and only AutomationActionExecutionService's own direct (non-mediator) call to
    /// ITicketService.MoveStage sets it true.</summary>
    public bool IsAutomationOriginated { get; set; }
}

/// <summary>One row of a ticket's stage history.</summary>
public class TicketStageTransitionModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    public Guid? FromStageId { get; set; }
    public string? FromStageName { get; set; }
    [Required]
    public Guid ToStageId { get; set; }
    [Required]
    public string ToStageName { get; set; } = string.Empty;
    [Required]
    public DateTime OccurredAt { get; set; }
    public Guid? ActorUserId { get; set; }
    [Required]
    public bool WasSkipped { get; set; }
    [Required]
    public bool IsAutomated { get; set; }
    public string? Note { get; set; }

    /// <summary>Set only when this transition targeted a Rejected- or Withdrawn-kind stage
    /// (TIER0-CHUNK9-SPEC.md §0 Decision 1/2).</summary>
    public Guid? OutcomeReasonId { get; set; }
}

/// <summary>GET /api/v1/tickets filter — AssignedTo matches the Angular board's "filter by all
/// users" requirement (null/omitted = every ticket, Guid.Empty = unassigned only). StageKind
/// filters across renamed stages, which is what "show me only live candidates" needs.</summary>
/// <summary>PagingCriteriaModel (Nullref.Common.ModelBases.Models) does not itself implement
/// IValidatableObject — unlike the old in-project PagingModel, it doesn't derive from
/// AbstractValidatableModel — so, following AuditEntrySearchModel's pattern, this implements the
/// interface directly rather than overriding a base Validate. See CONVENTIONS.md A5, and
/// contrast with FilterNodeModel, which has no base class to inherit validation from either.</summary>
public class TicketListQueryModel : PagingCriteriaModel, IValidatableObject
{
    public Guid? AssignedTo { get; set; }
    public Guid? StageId { get; set; }
    public StageKindConstants? StageKind { get; set; }

    /// <summary>An ad-hoc, unsaved structured filter (TIER0-CHUNK5-SPEC.md), ANDed with the
    /// fields above and with ApplyVisibility. Mutually exclusive with SavedViewId — see
    /// Validate().</summary>
    public FilterNodeModel? FilterAst { get; set; }

    /// <summary>Loads a SavedView's own FilterAst instead of an ad-hoc one. Mutually exclusive
    /// with FilterAst.</summary>
    public Guid? SavedViewId { get; set; }

    /// <summary>Optional filter — true returns only flagged tickets, false only unflagged, null
    /// (default) returns both (CONVENTIONS.md A10). TIER0-CHUNK22-SPEC.md §0 Decision 15 — this,
    /// plus the existing GET /tickets endpoint, is the whole "review queue" this chunk builds; no
    /// new endpoint.</summary>
    public bool? IntegrityFlagged { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (FilterAst != null && SavedViewId != null)
            yield return new ValidationResult(
                $"{nameof(FilterAst)} and {nameof(SavedViewId)} are mutually exclusive.",
                [nameof(FilterAst), nameof(SavedViewId)]);
    }
}

/// <summary>The anonymous public status portal's response (TIER0-CHUNK13-SPEC.md §0 Decisions
/// 1/2/7/8/9) — response-only, never bound as input, so plain IModel (no AbstractValidatableModel/
/// IValidatableObject), same shape PublicOfferModel already uses.</summary>
public class PublicTicketStatusModel : IModel
{
    [Required]
    public string JobTitle { get; set; } = string.Empty;
    [Required]
    public string CompanyName { get; set; } = string.Empty;
    public string? CompanyLogoUrl { get; set; }
    public string? CompanyPrimaryColorHex { get; set; }

    /// <summary>PipelineStage.CandidateFacingName, or the Decision 9 Kind-based fallback when
    /// it's null.</summary>
    [Required]
    public string StageLabel { get; set; } = string.Empty;

    [Required]
    public StageKindConstants StageKind { get; set; }

    /// <summary>Null when Ticket.AssignedToUserId is null — no company-wide fallback contact is
    /// ever invented (Decision 8).</summary>
    public string? ContactName { get; set; }

    public string? ContactEmail { get; set; }

    /// <summary>Null unless the current stage is Rejected/Withdrawn-kind AND
    /// Company.ShowOutcomeReasonToCandidates is true (Decision 1/7) — OutcomeReason.Name only,
    /// never any other OutcomeReason field.</summary>
    public string? OutcomeReasonName { get; set; }
}

/// <summary>One row of the ghosted-tickets worklist (TIER0-CHUNK13-SPEC.md §0 Decisions 5/6) —
/// response-only, plain IModel, same reasoning PublicTicketStatusModel above documents.</summary>
public class GhostedTicketModel : IModel
{
    [Required]
    public Guid TicketId { get; set; }
    [Required]
    public Guid CandidateId { get; set; }
    [Required]
    public string CandidateDisplayName { get; set; } = string.Empty;
    [Required]
    public Guid JobId { get; set; }
    [Required]
    public string JobTitle { get; set; } = string.Empty;
    [Required]
    public Guid StageId { get; set; }
    [Required]
    public string StageName { get; set; } = string.Empty;
    [Required]
    public int DaysSinceEnteredStage { get; set; }
}

/// <summary>POST /tickets/bulk/move-stage's request body (TIER0-CHUNK14-SPEC.md §0 Decisions
/// 3-6) — covers both bulk stage move AND bulk reject-with-template: moving a batch to a
/// Rejected-kind stage with OutcomeReasonId set is the "reject" half, and a supplied
/// EmailTemplateId additionally emails each successfully-moved ticket's candidate (the
/// "-with-template" half) in the same call.</summary>
public class BulkMoveStageModel : AbstractValidatableModel, IModel
{
    public List<Guid> TicketIds { get; set; } = [];
    [Required]
    public Guid ToStageId { get; set; }
    public Guid? OutcomeReasonId { get; set; }
    public Guid? EmailTemplateId { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (TicketIds.Count == 0)
            yield return new ValidationResult("At least one TicketId is required.", [nameof(TicketIds)]);

        if (ToStageId == Guid.Empty)
            yield return new ValidationResult("ToStageId is required.", [nameof(ToStageId)]);
    }
}
