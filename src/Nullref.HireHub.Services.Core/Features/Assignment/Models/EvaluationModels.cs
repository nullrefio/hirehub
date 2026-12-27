namespace Nullref.HireHub.Services.Core.Features.Assignment.Models;

/// <summary>One facility evaluation of a placement (Chunk 67b) with the Do Not Return state and its history. Staff-only: no candidate, Integration API or Mobile API contract carries it.</summary>
public class AssignmentEvaluationModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public Guid AssignmentId { get; set; }

    [Required]
    public AssignmentEvaluationSourceConstants Source { get; set; }

    /// <summary>1 to 5, or null when not rated.</summary>
    public int? Rating { get; set; }

    /// <summary>Would the facility take the clinician back? Null when not asked.</summary>
    public bool? WouldRehire { get; set; }

    /// <summary>True while a Do Not Return is in force (same as <see cref="IsDoNotReturnActive"/>; false once cleared).</summary>
    [Required]
    public bool DoNotReturn { get; set; }

    public DoNotReturnScopeConstants? DoNotReturnScope { get; set; }

    public string? Note { get; set; }

    [Required]
    public Guid RecordedByUserId { get; set; }

    public string? RecordedByName { get; set; }

    [Required]
    public DateTime RecordedAt { get; set; }

    public Guid? ClientContactId { get; set; }

    public string? ClientContactName { get; set; }

    public DateTime? DoNotReturnSetAt { get; set; }

    public Guid? DoNotReturnSetByUserId { get; set; }

    public string? DoNotReturnSetByName { get; set; }

    public DateTime? DoNotReturnClearedAt { get; set; }

    public Guid? DoNotReturnClearedByUserId { get; set; }

    public string? DoNotReturnClearedByName { get; set; }

    public string? DoNotReturnClearedReason { get; set; }

    /// <summary><c>DoNotReturn</c> and not cleared.</summary>
    [Required]
    public bool IsDoNotReturnActive { get; set; }
}

/// <summary>The evaluations of a ticket's assignment (<c>GET tickets/{id}/assignment/evaluation</c>): none, the staff row, the client contact's row or both. <see cref="CanManageDoNotReturn"/> tells the page whether to show the Do Not Return fieldset.</summary>
public class AssignmentEvaluationsModel : IModel
{
    [Required]
    public Guid TicketId { get; set; }

    /// <summary>Null when the ticket has no assignment yet.</summary>
    public Guid? AssignmentId { get; set; }

    [Required]
    public bool CanManageDoNotReturn { get; set; }

    [Required]
    public List<AssignmentEvaluationModel> Items { get; set; } = [];
}

/// <summary>
/// The body of <c>PUT tickets/{id}/assignment/evaluation</c>: the staff evaluation of the placement (an upsert). Rating 1 to 5, would the facility take them back, an optional note (up to 1000 characters) and the Do Not Return flag with its scope.
/// At least one of rating, would-rehire, Do Not Return or note is needed. A Do Not Return needs a scope. Changing the Do Not Return flag or scope needs ManageDoNotReturn (403 <c>manage_do_not_return_required</c>); a rating-only save does not.
/// </summary>
public class SaveAssignmentEvaluationModel : AbstractValidatableModel, IModel
{
    public const int MinRating = 1;
    public const int MaxRating = 5;

    public int? Rating { get; set; }

    public bool? WouldRehire { get; set; }

    [Required]
    public bool DoNotReturn { get; set; }

    public DoNotReturnScopeConstants? DoNotReturnScope { get; set; }

    public string? Note { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (Rating is { } rating && (rating < MinRating || rating > MaxRating))
            yield return new ValidationResult($"The rating must be between {MinRating} and {MaxRating}.", [nameof(Rating)]);

        var note = Note?.Trim();
        if (note != null && note.Length > TenantDataContext.Entity.AssignmentEvaluation.MaxLengthValues.Note)
            yield return new ValidationResult($"The note must be {TenantDataContext.Entity.AssignmentEvaluation.MaxLengthValues.Note} characters or fewer.", [nameof(Note)]);

        if (DoNotReturn && DoNotReturnScope == null)
            yield return new ValidationResult("Say whether Do Not Return covers this facility or every facility of the client.", [nameof(DoNotReturnScope)]);

        if (Rating == null && WouldRehire == null && !DoNotReturn && string.IsNullOrWhiteSpace(note))
            yield return new ValidationResult("Give a rating, say whether they would take them back, add a note or mark Do Not Return.", [nameof(Rating)]);
    }
}

/// <summary>The body of <c>POST tickets/{id}/assignment/evaluation/{evaluationId}/clear-do-not-return</c>: why the Do Not Return is lifted (3 to 500 characters, trimmed).</summary>
public class ClearDoNotReturnModel : AbstractValidatableModel, IModel
{
    public const int MinReasonLength = 3;

    [Required]
    public string Reason { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        var length = Reason?.Trim().Length ?? 0;
        if (length < MinReasonLength || length > TenantDataContext.Entity.AssignmentEvaluation.MaxLengthValues.DoNotReturnClearedReason)
            yield return new ValidationResult($"The reason must be {MinReasonLength} to {TenantDataContext.Entity.AssignmentEvaluation.MaxLengthValues.DoNotReturnClearedReason} characters.", [nameof(Reason)]);
    }
}

/// <summary>One active Do Not Return that applies to a clinician (Chunk 67b): where, who set it and when. Staff-only.</summary>
public class DoNotReturnModel : IModel
{
    [Required]
    public Guid EvaluationId { get; set; }

    [Required]
    public Guid AssignmentId { get; set; }

    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public DoNotReturnScopeConstants Scope { get; set; }

    [Required]
    public Guid FacilityId { get; set; }

    [Required]
    public string FacilityName { get; set; } = string.Empty;

    public Guid? ClientId { get; set; }

    public string? ClientName { get; set; }

    [Required]
    public DateTime SetAt { get; set; }

    public string? SetByName { get; set; }

    public string? Note { get; set; }

    [Required]
    public AssignmentEvaluationSourceConstants Source { get; set; }
}

/// <summary>What the facilities said about a clinician (<c>GET candidates/{id}/evaluation-summary</c>, Chunk 67b), over the candidate's tickets the caller may see: how many ratings, their average (one decimal), would-rehire counts and the active Do Not Returns.</summary>
public class CandidateEvaluationSummaryModel : IModel
{
    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public int RatedCount { get; set; }

    /// <summary>Null when nothing is rated.</summary>
    public decimal? AverageRating { get; set; }

    [Required]
    public int WouldRehireCount { get; set; }

    [Required]
    public int WouldNotRehireCount { get; set; }

    [Required]
    public List<DoNotReturnModel> DoNotReturns { get; set; } = [];
}
