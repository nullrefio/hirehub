namespace Nullref.HireHub.Services.Core.Features.Application.Models;

/// <summary>One entry in a RecordFunnelEvents batch (TIER0-CHUNK7-SPEC.md §5/§9) — capped at 25
/// entries per call by the controller/service, matching Decision 2's own 25-question ceiling.
/// SessionId is client-generated, once per form load, never tied to any Candidate/UserAccount.</summary>
public class FunnelEventModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid SessionId { get; set; }

    /// <summary>Null for a flow-level event (Started/Submitted); set for QuestionViewed/
    /// QuestionAnswered.</summary>
    public Guid? CustomFieldId { get; set; }

    [Required]
    public ApplicationFunnelEventTypeConstants EventType { get; set; }
}

/// <summary>Wraps RecordFunnelEvents' batch — the CommandQueryGenerator convention requires every
/// parameter after the first to be a model, never a bare value type (here, a bare List&lt;T&gt;).</summary>
public class RecordFunnelEventsAnonymousApplicationModel : AbstractValidatableModel, IModel
{
    public List<FunnelEventModel> Events { get; set; } = [];
}
