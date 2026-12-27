namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

/// <summary>One application (ticket) as a card of the recruiter app: the Today lists, the job board and the applications of a candidate card all use it,
/// so the app has one widget for it. Everything a card shows is on the row (candidate, job and stage are joined in the same query), so a page of cards
/// costs one query however many cards it holds.</summary>
public class RecruiterTicketCardModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string CandidateName { get; set; } = string.Empty;

    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    [Required]
    public Guid StageId { get; set; }

    [Required]
    public string StageName { get; set; } = string.Empty;

    [Required]
    public StageKindConstants StageKind { get; set; }

    /// <summary>When the ticket entered its current stage.</summary>
    [Required]
    public DateTime StageEnteredAt { get; set; }

    /// <summary>Whole days in the current stage at the time of the request.</summary>
    [Required]
    public int DaysInStage { get; set; }

    /// <summary>The stage's SLA (<c>PipelineStage.TargetDays</c>); null when the stage has none.</summary>
    public int? TargetDays { get; set; }

    /// <summary>True when the ticket sits in an Active stage past its target (the same rule as the board and the stalled digest).</summary>
    [Required]
    public bool IsStalled { get; set; }

    /// <summary>Why the card is blocked (<c>POST tickets/{id}/block</c> on the web); null when it is not. A block never stops a move, the app only shows it.</summary>
    public string? BlockedReason { get; set; }

    public Guid? AssignedToUserId { get; set; }

    public string? Source { get; set; }

    /// <summary>When the application was created.</summary>
    [Required]
    public DateTime AppliedAt { get; set; }
}

/// <summary>The body of <c>POST recruiter/tickets/{ticketId}/move</c>.</summary>
public class MobileMoveTicketModel : AbstractValidatableModel, IModel
{
    /// <summary>The target stage; it must belong to the ticket's job's pipeline.</summary>
    [Required]
    public Guid StageId { get; set; }

    /// <summary>An optional note recorded on the stage transition.</summary>
    [MaxLength(TenantDataContext.Entity.TicketStageTransition.MaxLengthValues.Note)]
    public string? Note { get; set; }

    /// <summary>Which opening the move fills, for a move to a Hired stage (required when the tenant requires openings for hires).</summary>
    public Guid? OpeningId { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (StageId == Guid.Empty)
            yield return new ValidationResult("StageId is required.", [nameof(StageId)]);
    }
}

/// <summary>The body of <c>POST recruiter/tickets/{ticketId}/reject</c>: rejecting is a move to the job's Rejected stage with a mandatory outcome reason.</summary>
public class MobileRejectTicketModel : AbstractValidatableModel, IModel
{
    /// <summary>An <c>OutcomeReason</c> of the Rejected kind (the board response lists them).</summary>
    [Required]
    public Guid OutcomeReasonId { get; set; }

    /// <summary>An optional note recorded on the stage transition.</summary>
    [MaxLength(TenantDataContext.Entity.TicketStageTransition.MaxLengthValues.Note)]
    public string? Note { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (OutcomeReasonId == Guid.Empty)
            yield return new ValidationResult("OutcomeReasonId is required.", [nameof(OutcomeReasonId)]);
    }
}

/// <summary>One reason a candidate can be rejected with.</summary>
public class RecruiterRejectReasonModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;
}
