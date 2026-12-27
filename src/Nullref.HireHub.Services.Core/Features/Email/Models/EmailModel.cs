using Nullref.HireHub.Services.Core.Features.Email.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Email.Models;

public class EmailTemplateModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public string Subject { get; set; } = string.Empty;
    [Required]
    public string Body { get; set; } = string.Empty;
}

public class SaveEmailTemplateModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public string Subject { get; set; } = string.Empty;
    [Required]
    public string Body { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Name))
            yield return new ValidationResult("Name is required.", [nameof(Name)]);

        if (string.IsNullOrWhiteSpace(Subject))
            yield return new ValidationResult("Subject is required.", [nameof(Subject)]);

        if (string.IsNullOrWhiteSpace(Body))
            yield return new ValidationResult("Body is required.", [nameof(Body)]);

        // TIER0-CHUNK9-SPEC.md §0 Decision 5: reject a template whose Subject/Body contains a
        // {{...}} token outside the fixed allow-list, naming the offending token.
        foreach (var token in EmailTemplateTokens.FindDisallowedTokens(Subject))
            yield return new ValidationResult($"Unknown template token '{{{{{token}}}}}' in Subject.", [nameof(Subject)]);

        foreach (var token in EmailTemplateTokens.FindDisallowedTokens(Body))
            yield return new ValidationResult($"Unknown template token '{{{{{token}}}}}' in Body.", [nameof(Body)]);
    }
}

public class OutcomeReasonModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public StageKindConstants StageKind { get; set; }
    public Guid? DefaultEmailTemplateId { get; set; }
}

public class SaveOutcomeReasonModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public StageKindConstants StageKind { get; set; }
    public Guid? DefaultEmailTemplateId { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Name))
            yield return new ValidationResult("Name is required.", [nameof(Name)]);

        // TIER0-CHUNK9-SPEC.md §0 Decision 1: Hired is deliberately excluded, and no other
        // StageKindConstants member is a valid "exit" reason category either.
        if (StageKind != StageKindConstants.Rejected && StageKind != StageKindConstants.Withdrawn)
            yield return new ValidationResult(
                $"StageKind must be {StageKindConstants.Rejected} or {StageKindConstants.Withdrawn}.",
                [nameof(StageKind)]);
    }
}

public class TicketEmailModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid TicketId { get; set; }
    public Guid? EmailTemplateId { get; set; }
    [Required]
    public string ToEmail { get; set; } = string.Empty;
    [Required]
    public string Subject { get; set; } = string.Empty;
    [Required]
    public string Body { get; set; } = string.Empty;
    [Required]
    public Guid SentByUserId { get; set; }
    [Required]
    public DateTime SentAt { get; set; }
}

/// <summary>Send from an existing template (EmailTemplateId set, Subject/Body ignored and instead
/// rendered from the template) OR ad-hoc (EmailTemplateId null, Subject/Body required and still
/// token-validated by ITicketEmailService.Send) — mutually exclusive. Does not derive from
/// AbstractValidatableModel (CONVENTIONS.md A5's second branch, same shape TicketListQueryModel's
/// FilterAst/SavedViewId mutual exclusivity uses) because it needs its own IValidatableObject.
/// Validate to express the "one or the other" rule with no other base class available.</summary>
public class SendTicketEmailModel : IValidatableObject, IModel
{
    public Guid? EmailTemplateId { get; set; }
    public string? Subject { get; set; }
    public string? Body { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (EmailTemplateId == null)
        {
            if (string.IsNullOrWhiteSpace(Subject))
                yield return new ValidationResult("Subject is required for an ad-hoc email (no EmailTemplateId supplied).", [nameof(Subject)]);

            if (string.IsNullOrWhiteSpace(Body))
                yield return new ValidationResult("Body is required for an ad-hoc email (no EmailTemplateId supplied).", [nameof(Body)]);
        }
    }
}
