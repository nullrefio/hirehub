using Nullref.HireHub.Services.Core.Features.Offer.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Offer.Models;

public class OfferLetterTemplateModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
    [Required]
    public string Subject { get; set; } = string.Empty;
    [Required]
    public string Body { get; set; } = string.Empty;
    [Required]
    public int Version { get; set; }
}

public class SaveOfferLetterTemplateModel : AbstractValidatableModel, IModel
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

        // TIER0-CHUNK11B-SPEC.md §0 Decision 6: reject a template whose Subject/Body contains a
        // {{...}} token outside OfferLetterTokens' fixed allow-list, naming the offending token.
        foreach (var token in OfferLetterTokens.FindDisallowedTokens(Subject))
            yield return new ValidationResult($"Unknown template token '{{{{{token}}}}}' in Subject.", [nameof(Subject)]);

        foreach (var token in OfferLetterTokens.FindDisallowedTokens(Body))
            yield return new ValidationResult($"Unknown template token '{{{{{token}}}}}' in Body.", [nameof(Body)]);
    }
}

public class OfferDeclineReasonModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
}

public class SaveOfferDeclineReasonModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Name { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Name))
            yield return new ValidationResult("Name is required.", [nameof(Name)]);
    }
}

/// <summary>The staff-facing read/write model over Offer. CompensationAmount/
/// CompensationCurrency are nullable here (unlike the entity, where CompensationAmount is a
/// required decimal) so ViewCompensation-stripping (TIER0-CHUNK11B-SPEC.md §0 Decision 11) can
/// null them out per caller without a second, parallel model.</summary>
public class OfferModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public Guid TicketId { get; set; }
    [Required]
    public OfferStatusConstants Status { get; set; }

    public decimal? CompensationAmount { get; set; }
    public string? CompensationCurrency { get; set; }

    [Required]
    public DateTime StartDate { get; set; }

    public Guid? OfferLetterTemplateId { get; set; }
    public string? RenderedSubject { get; set; }
    public string? RenderedBody { get; set; }

    public string? Token { get; set; }

    public DateTime? SubmittedForApprovalAt { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? RejectedByUserId { get; set; }
    public DateTime? RejectedAt { get; set; }
    public string? RejectionReason { get; set; }

    public DateTime? ExtendedAt { get; set; }

    public string? SignedByName { get; set; }
    public DateTime? SignedAt { get; set; }

    public Guid? OfferDeclineReasonId { get; set; }
    public DateTime? DeclinedAt { get; set; }

    public DateTime? RescindedAt { get; set; }
    public string? RescindedReason { get; set; }
}

/// <summary>Wraps Get's OfferId — the CommandQueryGenerator convention requires every parameter
/// after the first to be a model, never a bare value type.</summary>
public class GetOfferModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid OfferId { get; set; }
}

/// <summary>Wraps Update's OfferId alongside its existing SaveOfferModel body — SaveOfferModel
/// itself is not extended with OfferId since it is shared with Create, which has no offer id.</summary>
public class UpdateOfferModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid OfferId { get; set; }
    [Required]
    public SaveOfferModel Offer { get; set; } = new();
}

/// <summary>Wraps SubmitForApproval's OfferId — same convention as GetOfferModel above.</summary>
public class SubmitForApprovalOfferModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid OfferId { get; set; }
}

/// <summary>Wraps Approve's OfferId — same convention as GetOfferModel above.</summary>
public class ApproveOfferModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid OfferId { get; set; }
}

/// <summary>Create/Update input — only while Status == Draft (IOfferService enforces this, not
/// this model).</summary>
public class SaveOfferModel : AbstractValidatableModel, IModel
{
    [Required]
    public decimal CompensationAmount { get; set; }
    [Required]
    public string CompensationCurrency { get; set; } = "USD";
    [Required]
    public DateTime StartDate { get; set; }
    public Guid? OfferLetterTemplateId { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (CompensationAmount <= 0)
            yield return new ValidationResult("CompensationAmount must be greater than zero.", [nameof(CompensationAmount)]);

        if (string.IsNullOrWhiteSpace(CompensationCurrency))
            yield return new ValidationResult("CompensationCurrency is required.", [nameof(CompensationCurrency)]);
    }
}

public class RejectOfferModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid OfferId { get; set; }
    [Required]
    public string RejectionReason { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(RejectionReason))
            yield return new ValidationResult("RejectionReason is required.", [nameof(RejectionReason)]);
    }
}

/// <summary>Carries only the route's offer id — everything Extend needs beyond that
/// (OfferLetterTemplateId) already lives on the Offer row.</summary>
public class ExtendOfferModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid OfferId { get; set; }
}

public class RescindOfferModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid OfferId { get; set; }
    [Required]
    public string RescindedReason { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(RescindedReason))
            yield return new ValidationResult("RescindedReason is required.", [nameof(RescindedReason)]);
    }
}

/// <summary>The candidate-facing read — RenderedSubject/RenderedBody, Status, and nothing else.
/// No structured CompensationAmount field: the rendered letter text is the one place a candidate
/// sees the number (TIER0-CHUNK11B-SPEC.md §5) — no second disclosure surface.</summary>
public class PublicOfferModel : IModel
{
    [Required]
    public OfferStatusConstants Status { get; set; }
    [Required]
    public string RenderedSubject { get; set; } = string.Empty;
    [Required]
    public string RenderedBody { get; set; } = string.Empty;
}

public class AcceptOfferModel : AbstractValidatableModel, IModel
{
    [Required]
    public string SignedByName { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(SignedByName))
            yield return new ValidationResult("SignedByName is required.", [nameof(SignedByName)]);
    }
}

/// <summary>OfferDeclineReasonId is nullable — a candidate may decline without giving a
/// reason.</summary>
public class DeclineOfferModel : AbstractValidatableModel, IModel
{
    public Guid? OfferDeclineReasonId { get; set; }
}

/// <summary>The tenant-wide offer-approvals queue row (GET /tickets/pending-approval-offers,
/// staff-facing follow-up, 2026-09-25) -- every Offer currently PendingApproval, enriched with
/// candidate/job context so an approver does not need to open each ticket individually to know
/// who/what they are approving. Mirrors GhostedTicketModel's shape/purpose
/// (TicketService.GetGhostedTickets) for a different worklist. CompensationAmount/
/// CompensationCurrency follow the same ViewCompensation-gated masking OfferModel itself uses
/// (OfferService.StripCompensationIfNeeded) -- null, not zero/empty, for a caller without that
/// permission.</summary>
public class PendingApprovalOfferModel : IModel
{
    [Required]
    public Guid OfferId { get; set; }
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
    public decimal? CompensationAmount { get; set; }
    public string? CompensationCurrency { get; set; }
    [Required]
    public DateTime StartDate { get; set; }
    [Required]
    public DateTime SubmittedForApprovalAt { get; set; }
}
