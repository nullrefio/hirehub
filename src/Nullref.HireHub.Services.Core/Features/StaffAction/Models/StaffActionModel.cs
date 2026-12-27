namespace Nullref.HireHub.Services.Core.Features.StaffAction.Models;

/// <summary>Body of the anonymous "what is this link for?" call (Chunk 51). The token is the opaque value from the link's URL
/// fragment; it travels in the request body, never in a URL, and only its hash is ever stored.</summary>
public class ResolveStaffActionModel : AbstractValidatableModel, IModel
{
    public const int MaxTokenLength = 200;

    [Required]
    [MaxLength(MaxTokenLength)]
    public string Token { get; set; } = string.Empty;
}

/// <summary>Body of the anonymous "do it" call (Chunk 51). Nothing happens until this is sent, which the landing page does
/// only when the person presses a button, so an email scanner that opens the link cannot use it up.</summary>
public class ExecuteStaffActionModel : AbstractValidatableModel, IModel
{
    public const int MaxCommentLength = 500;

    [Required]
    [MaxLength(ResolveStaffActionModel.MaxTokenLength)]
    public string Token { get; set; } = string.Empty;

    [Required]
    public StaffActionDecisionConstants Decision { get; set; }

    /// <summary>Reject only: the reason recorded on the offer. Optional; a fixed sentence is recorded when it is blank.</summary>
    [MaxLength(ExecuteStaffActionModel.MaxCommentLength)]
    public string? Comment { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Token))
            yield return new ValidationResult("Token is required.", [nameof(Token)]);

        if (!Enum.IsDefined(Decision))
            yield return new ValidationResult("Decision is not valid.", [nameof(Decision)]);
    }
}

/// <summary>What a staff action link is for, and whether it can be used now (Chunk 51). Only <see cref="StaffActionStateConstants.Valid"/>
/// carries the details; every other state is the state alone, so a stale or forged link shows nothing about the tenant.</summary>
public class StaffActionSummaryModel : AbstractValidatableModel, IModel
{
    [Required]
    public StaffActionStateConstants State { get; set; }

    public StaffActionPurposeConstants? Purpose { get; set; }

    /// <summary>The choices the page may offer right now.</summary>
    [Required]
    public List<StaffActionDecisionConstants> AllowedDecisions { get; set; } = [];

    /// <summary>The person the action will be recorded as (the link is theirs alone), e.g. "Jane Doe".</summary>
    public string? ActingAsName { get; set; }

    public string? CandidateName { get; set; }

    public string? JobTitle { get; set; }

    /// <summary>OfferDecision: null. TicketAdvance: the stage the candidate is in now.</summary>
    public string? CurrentStageName { get; set; }

    /// <summary>TicketAdvance: the stage the link moves the candidate to.</summary>
    public string? NextStageName { get; set; }

    /// <summary>OfferDecision: the planned start date.</summary>
    public DateTime? StartDate { get; set; }

    /// <summary>OfferDecision: the compensation, shown here and never in the email. Null (with
    /// <see cref="CompensationHidden"/> true) when the person does not hold ViewCompensation.</summary>
    public decimal? CompensationAmount { get; set; }

    public string? CompensationCurrency { get; set; }

    [Required]
    public bool CompensationHidden { get; set; }

    /// <summary>For the "Open in HireHub" link: /tickets/{TicketId}.</summary>
    public Guid? TicketId { get; set; }

    public DateTime? ExpiresAtUtc { get; set; }
}

/// <summary>Outcome of pressing a button on the staff action page (Chunk 51).</summary>
public class StaffActionResultModel : AbstractValidatableModel, IModel
{
    /// <summary>True when the action was carried out. Otherwise <see cref="State"/> says why not.</summary>
    [Required]
    public bool Succeeded { get; set; }

    [Required]
    public StaffActionStateConstants State { get; set; }

    public StaffActionPurposeConstants? Purpose { get; set; }

    /// <summary>What was done, for the success message, e.g. "Approved" or "Moved to Onsite".</summary>
    public string? Outcome { get; set; }

    public Guid? TicketId { get; set; }
}
