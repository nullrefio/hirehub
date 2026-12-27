namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

/// <summary>
/// Everything waiting for the signed-in recruiter's decision (<c>GET recruiter/approvals</c>, MOBILE-APP-PLAN.md section 5.2): offers pending approval
/// (<c>ApproveOffer</c>), openings pending approval (<c>ApproveOpenings</c>) and job kickoffs where the caller holds a role whose sign-off is still open.
/// A section the caller has no right to is empty, never a 403, so the same screen serves every role.
/// </summary>
public class RecruiterApprovalsModel : AbstractValidatableModel, IModel
{
    [Required]
    public List<ApprovalOfferModel> Offers { get; set; } = [];

    [Required]
    public List<ApprovalOpeningModel> Openings { get; set; } = [];

    [Required]
    public List<ApprovalKickoffModel> Kickoffs { get; set; } = [];

    /// <summary>Offers, openings and kickoffs together: the badge of the Approvals row.</summary>
    [Required]
    public int Total { get; set; }
}

/// <summary>An offer waiting for my approval. The compensation is null unless I hold <c>ViewCompensation</c>.</summary>
public class ApprovalOfferModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid OfferId { get; set; }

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

    public string? JobLocation { get; set; }

    public decimal? CompensationAmount { get; set; }

    public string? CompensationCurrency { get; set; }

    [Required]
    public DateTime StartDate { get; set; }

    [Required]
    public DateTime SubmittedAt { get; set; }
}

/// <summary>An opening of a job waiting for approval.</summary>
public class ApprovalOpeningModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid OpeningId { get; set; }

    [Required]
    public string OpeningCode { get; set; } = string.Empty;

    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    public string? JobLocation { get; set; }

    [Required]
    public DateTime RequestedAt { get; set; }
}

/// <summary>A job kickoff the caller still has to sign off in a role they hold on the job.</summary>
public class ApprovalKickoffModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    public string? JobLocation { get; set; }

    /// <summary>The roles (HiringManager, Recruiter, Coordinator) the caller holds on the job whose slot is still unsigned.</summary>
    [Required]
    public List<JobRoleConstants> RolesToSign { get; set; } = [];

    [Required]
    public string Objectives { get; set; } = string.Empty;

    [Required]
    public string Qualifications { get; set; } = string.Empty;

    /// <summary>How many of the three slots are signed (0 to 3).</summary>
    [Required]
    public int SignedCount { get; set; }
}

/// <summary>The body of the approve routes. The note is optional and recorded nowhere the web does not record one (the web has no approval note), so it is
/// accepted for forward compatibility only.</summary>
public class MobileApproveModel : AbstractValidatableModel, IModel
{
    public string? Note { get; set; }
}

/// <summary>The body of the reject routes: the note is the reason and is required (an offer's RejectionReason, an opening's CloseReason).</summary>
public class MobileRejectApprovalModel : AbstractValidatableModel, IModel
{
    public const int MaxNoteLength = 500;

    [Required]
    public string Note { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Note))
            yield return new ValidationResult("A note is required to reject.", [nameof(Note)]);
        else if (Note.Trim().Length > MaxNoteLength)
            yield return new ValidationResult($"Note must be {MaxNoteLength} characters or fewer.", [nameof(Note)]);
    }
}

/// <summary>The body of <c>POST recruiter/kickoffs/{jobId}/sign</c>: which of my roles on the job signs.</summary>
public class MobileSignKickoffModel : AbstractValidatableModel, IModel
{
    [Required]
    public JobRoleConstants Role { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (Role is not (JobRoleConstants.HiringManager or JobRoleConstants.Recruiter or JobRoleConstants.Coordinator))
            yield return new ValidationResult("Role must be HiringManager, Recruiter or Coordinator.", [nameof(Role)]);
    }
}

public enum ApprovalDecisionKindConstants
{
    Offer = 0,
    Opening = 1,
    Kickoff = 2,
}

/// <summary>The outcome of a decision: what was decided, the new status (Approved, Rejected, Signed) and when.</summary>
public class ApprovalDecisionResultModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public ApprovalDecisionKindConstants Kind { get; set; }

    [Required]
    public string Status { get; set; } = string.Empty;

    [Required]
    public DateTime DecidedAt { get; set; }
}
