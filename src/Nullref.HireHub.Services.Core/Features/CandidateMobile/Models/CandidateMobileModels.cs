using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateHub.Models;
using Nullref.HireHub.Services.Core.Features.Interview.Models;

namespace Nullref.HireHub.Services.Core.Features.CandidateMobile.Models;

// Everything here is what the CANDIDATE may see (MOBILE-APP-PLAN.md sections 6.2 and 8): response models are plain, hand-picked projections. Nothing in them is ever
// copied from an internal entity wholesale, so a column added to Ticket, Job or Offer later does not leak. Never present: internal stage names, stage transition notes
// and actors, automation flags, candidate notes, scorecards, the job's recruiter or hiring team, confidentiality flags.

/// <summary>Something the candidate can do right now (the "Needs your attention" card and the pending actions of an application). Unlike the web hub's pending action it
/// carries the id of the slot offer or offer to open in the app, never the token.</summary>
public class CandidateAttentionActionModel : IModel
{
    [Required]
    public CandidatePendingActionKindConstants Kind { get; set; }

    /// <summary>The InterviewSlotOffer id (ScheduleInterview) or the Offer id (RespondToOffer): the id of <c>GET candidate/interviews/slot-offers/{id}</c> or <c>GET candidate/offers/{id}</c>.</summary>
    [Required]
    public Guid ReferenceId { get; set; }

    /// <summary>When a slot offer lapses; null for an offer, which has no expiry.</summary>
    public DateTime? ExpiresAt { get; set; }
}

/// <summary>A "needs your attention" card on Home: an action plus which application it is on.</summary>
public class CandidateAttentionItemModel : IModel
{
    [Required]
    public CandidatePendingActionKindConstants Kind { get; set; }

    [Required]
    public Guid ReferenceId { get; set; }

    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    public DateTime? ExpiresAt { get; set; }
}

/// <summary>One of the candidate's applications in short (the Applications list and Home). The stage is the candidate-facing one only
/// (<c>PipelineStage.CandidateFacingName</c> or the Kind fallback), the same rule as the status portal and the web hub.</summary>
public class CandidateMobileApplicationModel : IModel
{
    /// <summary>The Ticket id (the application's id; also what a message about the application is keyed by).</summary>
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    public string? Facility { get; set; }

    /// <summary>Chunk 57b: the id of the facility record behind <see cref="Facility"/> (the text is the facility's name), null for a job that has only text. Additive: the text stays.</summary>
    public Guid? FacilityId { get; set; }

    /// <summary>Chunk 57b: the client (health system, hospital, clinic or MSP) the facility belongs to; null with no facility record.</summary>
    public Guid? ClientId { get; set; }

    public string? Location { get; set; }

    [Required]
    public string StageLabel { get; set; } = string.Empty;

    [Required]
    public StageKindConstants StageKind { get; set; }

    [Required]
    public DateTime AppliedAt { get; set; }

    /// <summary>When the application entered its current stage ("last updated").</summary>
    [Required]
    public DateTime LastUpdatedAt { get; set; }

    public string? ContactName { get; set; }

    public string? ContactEmail { get; set; }

    /// <summary>Null unless the stage is Rejected/Withdrawn-kind AND Company.ShowOutcomeReasonToCandidates is true.</summary>
    public string? OutcomeReasonName { get; set; }

    [Required]
    public List<CandidateAttentionActionModel> PendingActions { get; set; } = [];
}

/// <summary><c>GET candidate/home</c>: the agency, what needs the candidate, and their live applications.</summary>
public class CandidateHomeModel : IModel
{
    [Required]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    public string CompanyName { get; set; } = string.Empty;

    public string? CompanyLogoUrl { get; set; }

    public string? CompanyPrimaryColorHex { get; set; }

    [Required]
    public string TenantSlug { get; set; } = string.Empty;

    /// <summary>Interview times to pick and offers to answer, interviews first, the soonest-expiring first.</summary>
    [Required]
    public List<CandidateAttentionItemModel> NeedsAttention { get; set; } = [];

    /// <summary>Applications still in play (Active or OnHold stage), most recently updated first, at most 20.</summary>
    [Required]
    public List<CandidateMobileApplicationModel> ActiveApplications { get; set; } = [];

    /// <summary>Whether to show the "Is this still right?" card (availability confirmed 30 or more days ago).</summary>
    [Required]
    public CandidateAvailabilityPromptModel Availability { get; set; } = new();
}

/// <summary>A step of the candidate's status timeline. Only candidate-facing stages appear; a move between stages that carry the same label is one step.</summary>
public class CandidateTimelineEntryModel : IModel
{
    [Required]
    public string Label { get; set; } = string.Empty;

    [Required]
    public StageKindConstants Kind { get; set; }

    [Required]
    public DateTime OccurredAt { get; set; }
}

/// <summary>The job as the candidate may read it. Only fields the career site already shows; no recruiter, no hiring team, no internal id. The job id is the one in the public career-site URL (the app uses it to
/// make a referral link to the job).</summary>
public class CandidateJobDetailsModel : IModel
{
    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string Title { get; set; } = string.Empty;

    public string? Facility { get; set; }

    /// <summary>Chunk 57b: the id of the facility record behind <see cref="Facility"/> (the text is the facility's name), null for a job that has only text. Additive: the text stays.</summary>
    public Guid? FacilityId { get; set; }

    /// <summary>Chunk 57b: the client (health system, hospital, clinic or MSP) the facility belongs to; null with no facility record.</summary>
    public Guid? ClientId { get; set; }

    public string? Location { get; set; }

    public string? Specialty { get; set; }

    public string? EmploymentType { get; set; }

    public string? Shift { get; set; }

    public DateTime? StartDate { get; set; }

    public int? DurationWeeks { get; set; }

    public string? Summary { get; set; }

    public string? Description { get; set; }
}

/// <summary>An interview the candidate has booked (a Scheduled panel in the future). Only when and where: no interviewers, no notes.</summary>
public class CandidateUpcomingInterviewModel : IModel
{
    [Required]
    public DateTime ScheduledStart { get; set; }

    [Required]
    public DateTime ScheduledEnd { get; set; }

    /// <summary>A place or a video link, when staff entered one.</summary>
    public string? Location { get; set; }
}

/// <summary><c>GET candidate/applications/{id}</c>.</summary>
public class CandidateApplicationDetailModel : IModel
{
    [Required]
    public CandidateMobileApplicationModel Application { get; set; } = new();

    [Required]
    public CandidateJobDetailsModel Job { get; set; } = new();

    /// <summary>Oldest first.</summary>
    [Required]
    public List<CandidateTimelineEntryModel> Timeline { get; set; } = [];

    [Required]
    public List<CandidateUpcomingInterviewModel> UpcomingInterviews { get; set; } = [];

    /// <summary>The job's credential checklist built from the candidate's wallet ("2 of 5 done"). Empty (no items, zero counts) when the job asks for nothing.</summary>
    [Required]
    public CredentialChecklistModel CredentialChecklist { get; set; } = new();
}

/// <summary><c>GET candidate/interviews/slot-offers/{id}</c>. Unlike the token page, a closed offer is still readable (to show "you picked Tue 10:00" or "this offer has
/// expired"). Interviewers are never named.</summary>
public class CandidateSlotOfferModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    [Required]
    public string CompanyName { get; set; } = string.Empty;

    [Required]
    public InterviewSlotOfferStatusConstants Status { get; set; }

    /// <summary>"Expired" is never stored: true when the offer is still Open but its time has passed.</summary>
    [Required]
    public bool IsExpired { get; set; }

    [Required]
    public DateTime ExpiresAt { get; set; }

    [Required]
    public List<InterviewSlotOptionModel> Options { get; set; } = [];
}

/// <summary>A reason the candidate may give for declining an offer.</summary>
public class CandidateOfferDeclineReasonModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;
}

/// <summary><c>GET candidate/offers/{id}</c>. The candidate only ever sees an offer that was extended to them (Extended, Accepted, Declined): a draft, one awaiting approval,
/// a rejected or a rescinded offer is a 404, so internal approval state never leaks. The compensation is the figure in the letter they were sent.</summary>
public class CandidateOfferModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    [Required]
    public string CompanyName { get; set; } = string.Empty;

    [Required]
    public OfferStatusConstants Status { get; set; }

    [Required]
    public string RenderedSubject { get; set; } = string.Empty;

    [Required]
    public string RenderedBody { get; set; } = string.Empty;

    [Required]
    public decimal CompensationAmount { get; set; }

    [Required]
    public string CompensationCurrency { get; set; } = string.Empty;

    [Required]
    public DateTime StartDate { get; set; }

    public DateTime? ExtendedAt { get; set; }

    public string? SignedByName { get; set; }

    public DateTime? SignedAt { get; set; }

    public DateTime? DeclinedAt { get; set; }

    /// <summary>Filled only while the offer is still Extended (the choices for the decline sheet).</summary>
    [Required]
    public List<CandidateOfferDeclineReasonModel> DeclineReasons { get; set; } = [];
}

/// <summary><c>GET candidate/profile</c>: who the candidate is, from the newest Candidate row of their email, plus the agency.</summary>
public class CandidateProfileModel : IModel
{
    [Required]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    public string LastName { get; set; } = string.Empty;

    /// <summary>The sign-in identity: read-only.</summary>
    [Required]
    public string Email { get; set; } = string.Empty;

    public string? Phone { get; set; }

    /// <summary>Chunk 68a: the candidate's own home city (ZIP, city and state only; no street address is ever stored). Changed with <c>PUT candidate/profile/home-location</c>.</summary>
    public string? HomeCity { get; set; }

    public string? HomeState { get; set; }

    public string? HomePostalCode { get; set; }

    [Required]
    public string CompanyName { get; set; } = string.Empty;

    public string? CompanyLogoUrl { get; set; }

    [Required]
    public string TenantSlug { get; set; } = string.Empty;
}

/// <summary><c>PUT candidate/profile/phone</c>.</summary>
public class UpdateCandidatePhoneModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(TenantDataContext.Entity.Candidate.MaxLengthValues.Phone)]
    public string Phone { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        var phone = Phone?.Trim() ?? string.Empty;
        var digits = phone.Count(char.IsDigit);
        if (phone.Any(c => !char.IsDigit(c) && c is not ('+' or ' ' or '(' or ')' or '-' or '.')) || phone.LastIndexOf('+') > 0 || digits is < 7 or > 15)
            yield return new ValidationResult("Enter a phone number with 7 to 15 digits (digits, spaces and + ( ) - . only).", [nameof(Phone)]);
    }
}

/// <summary><c>POST candidate/data-deletion-request</c>.</summary>
public class RequestDataDeletionModel : AbstractValidatableModel, IModel
{
    [MaxLength(TenantDataContext.Entity.CandidateDataDeletionRequest.MaxLengthValues.Reason)]
    public string? Reason { get; set; }
}

/// <summary>The candidate's deletion request as they see it.</summary>
public class CandidateDataDeletionRequestModel : IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public CandidateDataDeletionStatusConstants Status { get; set; }

    [Required]
    public DateTime RequestedAt { get; set; }

    public DateTime? ProcessedAt { get; set; }
}
