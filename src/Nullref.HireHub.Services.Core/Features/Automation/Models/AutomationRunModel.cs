using System.Diagnostics.CodeAnalysis;

namespace Nullref.HireHub.Services.Core.Features.Automation.Models;

/// <summary>The per-execution audit/dedupe log of one AutomationRule firing
/// (TIER0-CHUNK17-SPEC.md §0 Decision 8/§4) — the read-only shape IAutomationService.ListRuns
/// returns, answering "why did this candidate get this email/move."</summary>
public class AutomationRunModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public Guid AutomationRuleId { get; set; }

    /// <summary>Null only for a CandidateCreated/TagApplied firing — those two trigger kinds
    /// fire on Candidate, not Ticket.</summary>
    public Guid? TicketId { get; set; }

    public Guid? CandidateId { get; set; }

    [Required]
    public AutomationTriggerKindConstants TriggerKind { get; set; }

    [Required]
    public DateTime TriggeredAt { get; set; }

    [Required]
    public bool ConditionPassed { get; set; }

    /// <summary>Empty when ConditionPassed is false — no actions ran.</summary>
    public List<AutomationRunActionResultModel> ActionResults { get; set; } = [];

    /// <summary>The batch-cap rejection message (§0 Decision 15a) or an unexpected failure
    /// before any per-action try/catch could run.</summary>
    public string? Error { get; set; }
}

/// <summary>One AutomationAction's outcome within an AutomationRun — mirrors the Workflow
/// feature's own EffectExecutionResultModel field-for-field, same reasoning that class
/// documents on itself.</summary>
public class AutomationRunActionResultModel : AbstractValidatableModel, IModel
{
    public AutomationActionKindConstants ActionKind { get; set; }

    public bool Succeeded { get; set; }

    public string? Error { get; set; }
}

/// <summary>Query params for IAutomationService.ListRuns (CONVENTIONS.md A10). No extra filters
/// beyond PagingCriteriaModel's own inherited PageNumber/PageSize/Search/Order — the
/// automationRuleId scope is a separate method parameter, not a query field, since ListRuns is
/// always scoped to one rule. A named, IValidatableObject-implementing subclass rather than the
/// bare library PagingCriteriaModel type itself: PagingCriteriaModel/SearchCriteriaModel derive
/// from object, not AbstractValidatableModel (CONVENTIONS.md A10's own note), so a query
/// parameter's .Validate() call (A5) needs a type that actually implements IValidatableObject —
/// every other PagingCriteriaModel-derived query model in this codebase (AuditEntrySearchModel,
/// AutomationRuleQueryModel above) follows the same shape even with nothing of its own to
/// validate.</summary>
public class AutomationRunQueryModel : PagingCriteriaModel, IValidatableObject
{
    [ExcludeFromCodeCoverage]
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => [];
}
