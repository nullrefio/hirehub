namespace Nullref.HireHub.Services.Core.Features.Interview.Models;

public class InterviewPanelModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid TicketId { get; set; }
    [Required]
    public InterviewPanelStatusConstants Status { get; set; }
    [Required]
    public DateTime ScheduledStart { get; set; }
    [Required]
    public DateTime ScheduledEnd { get; set; }
    public string? Location { get; set; }
    public string? Notes { get; set; }
    public Guid? InterviewSlotOfferId { get; set; }
    public List<Guid> ParticipantUserIds { get; set; } = [];
}

public class SaveInterviewPanelModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateTime ScheduledStart { get; set; }
    [Required]
    public DateTime ScheduledEnd { get; set; }
    public string? Location { get; set; }
    public string? Notes { get; set; }
    public List<Guid> ParticipantUserIds { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (ScheduledEnd <= ScheduledStart)
            yield return new ValidationResult("ScheduledEnd must be after ScheduledStart.", [nameof(ScheduledEnd)]);

        if (ParticipantUserIds.Count == 0)
            yield return new ValidationResult("At least one participant is required.", [nameof(ParticipantUserIds)]);

        if (ParticipantUserIds.Distinct().Count() != ParticipantUserIds.Count)
            yield return new ValidationResult("ParticipantUserIds must not contain duplicates.", [nameof(ParticipantUserIds)]);

        // Each id's JobRole is checked at the service layer (TIER0-CHUNK10-SPEC.md §0 Decision 3)
        // — that check needs TenantContext access, which a model's own Validate() doesn't have.
    }
}

/// <summary>Wraps Update's PanelId — the CommandQueryGenerator convention requires every
/// parameter after the first to be a model, never a bare value type.</summary>
public class UpdateInterviewSchedulingModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid PanelId { get; set; }
    [Required]
    public SaveInterviewPanelModel Panel { get; set; } = new();
}

/// <summary>Wraps Cancel's PanelId — same convention as UpdateInterviewSchedulingModel above.</summary>
public class CancelInterviewSchedulingModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid PanelId { get; set; }
}

public class SaveInterviewSlotOfferModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateTime ExpiresAt { get; set; }
    public List<Guid> ParticipantUserIds { get; set; } = [];
    public List<InterviewSlotOptionInputModel> Options { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (ExpiresAt <= DateTime.UtcNow)
            yield return new ValidationResult("ExpiresAt must be in the future.", [nameof(ExpiresAt)]);

        if (ParticipantUserIds.Count == 0)
            yield return new ValidationResult("At least one participant is required.", [nameof(ParticipantUserIds)]);

        if (ParticipantUserIds.Distinct().Count() != ParticipantUserIds.Count)
            yield return new ValidationResult("ParticipantUserIds must not contain duplicates.", [nameof(ParticipantUserIds)]);

        // TIER0-CHUNK10-SPEC.md §0 Decision 4: 1-10 options, plenty for "pick one of these
        // times" without inviting a candidate-facing form that never ends.
        if (Options.Count is < 1 or > 10)
            yield return new ValidationResult("Options must contain between 1 and 10 entries.", [nameof(Options)]);

        foreach (var option in Options)
        {
            if (option.End <= option.Start)
                yield return new ValidationResult("Every option's End must be after its Start.", [nameof(Options)]);
        }
    }
}

public class InterviewSlotOptionInputModel : AbstractValidatableModel, IModel
{
    [Required]
    public DateTime Start { get; set; }
    [Required]
    public DateTime End { get; set; }
}

public class InterviewSlotOfferModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid TicketId { get; set; }
    [Required]
    public string Token { get; set; } = string.Empty;
    [Required]
    public InterviewSlotOfferStatusConstants Status { get; set; }
    [Required]
    public DateTime ExpiresAt { get; set; }
    [Required]
    public Guid CreatedByUserId { get; set; }
    public List<Guid> ParticipantUserIds { get; set; } = [];
    public List<InterviewSlotOptionModel> Options { get; set; } = [];
}

public class InterviewSlotOptionModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public DateTime Start { get; set; }
    [Required]
    public DateTime End { get; set; }
    [Required]
    public bool WasSelected { get; set; }
}

/// <summary>The anonymous candidate-facing read — deliberately narrower than
/// InterviewSlotOfferModel: no Token (the URL already carries it), no CreatedByUserId, no
/// ParticipantUserIds (interviewer identities aren't the candidate's business), and Options omits
/// WasSelected pre-selection since nothing is selected yet on an Open offer (still present,
/// always false, if read after fulfillment — harmless, not hidden).</summary>
public class PublicInterviewSlotOfferModel : IModel
{
    [Required]
    public InterviewSlotOfferStatusConstants Status { get; set; }
    [Required]
    public DateTime ExpiresAt { get; set; }
    [Required]
    public string JobTitle { get; set; } = string.Empty;
    [Required]
    public string CompanyName { get; set; } = string.Empty;
    public List<InterviewSlotOptionModel> Options { get; set; } = [];
}

/// <summary>Wraps Cancel's OfferId — same CommandQueryGenerator convention as
/// CancelInterviewSchedulingModel above.</summary>
public class CancelInterviewSlotOfferModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid OfferId { get; set; }
}

public class SelectInterviewSlotModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid InterviewSlotOptionId { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (InterviewSlotOptionId == Guid.Empty)
            yield return new ValidationResult("InterviewSlotOptionId is required.", [nameof(InterviewSlotOptionId)]);
    }
}

/// <summary>What the candidate sees after picking — just enough to confirm, nothing else.</summary>
public class PublicInterviewConfirmationModel : IModel
{
    [Required]
    public DateTime ScheduledStart { get; set; }
    [Required]
    public DateTime ScheduledEnd { get; set; }
    public string? Location { get; set; }
}
