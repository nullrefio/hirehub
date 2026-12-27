namespace Nullref.HireHub.Services.Core.Features.CandidateHub.Models;

/// <summary>What a pending action asks the candidate to do (CANDIDATE-HUB-PLAN.md §2.5). Serialized
/// as its name, like every enum in this API.</summary>
public enum CandidatePendingActionKindConstants
{
    /// <summary>An open, unexpired InterviewSlotOffer is waiting for the candidate to pick a slot.</summary>
    ScheduleInterview = 0,

    /// <summary>An Offer was extended and is waiting for the candidate to accept or decline.</summary>
    RespondToOffer = 1,
}

/// <summary>The signed-in candidate and the company they applied to (GET candidate/me) — response-only,
/// plain IModel, same shape PublicTicketStatusModel uses.</summary>
public class CandidateHubMeModel : IModel
{
    /// <summary>FirstName of the most recently created Candidate row matching the session's email.</summary>
    [Required]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string CompanyName { get; set; } = string.Empty;

    public string? CompanyLogoUrl { get; set; }

    public string? CompanyPrimaryColorHex { get; set; }

    /// <summary>The tenant slug of the session, so the frontend can link to the existing
    /// scheduling/:slug/:token and offers/:slug/:token pages.</summary>
    [Required]
    public string TenantSlug { get; set; } = string.Empty;
}

/// <summary>Something the candidate can do right now on one of their applications. Token is the
/// existing opaque token of the InterviewSlotOffer / Offer, which the existing public scheduling and
/// offer pages already accept, so those flows are reused unchanged.</summary>
public class CandidatePendingActionModel : IModel
{
    [Required]
    public CandidatePendingActionKindConstants Kind { get; set; }

    [Required]
    public string Token { get; set; } = string.Empty;

    /// <summary>Set for ScheduleInterview (when the slot offer lapses); null for RespondToOffer, an
    /// Offer has no expiry.</summary>
    public DateTime? ExpiresAt { get; set; }
}

/// <summary>One of the candidate's applications (GET candidate/applications). Only what the
/// anonymous status portal already shows for the same ticket, plus the applied date and pending
/// actions. Only the ticket id is exposed, for messaging.</summary>
public class CandidateApplicationModel : IModel
{
    /// <summary>The candidacy's Ticket id. The candidate already owns this row (it is looked up by the
    /// session's email), and messaging needs it to open a conversation about this application.</summary>
    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    /// <summary>Ticket.CreatedTimestamp.</summary>
    [Required]
    public DateTime AppliedAt { get; set; }

    /// <summary>PipelineStage.CandidateFacingName, or the Kind-based fallback.</summary>
    [Required]
    public string StageLabel { get; set; } = string.Empty;

    [Required]
    public StageKindConstants StageKind { get; set; }

    [Required]
    public DateTime EnteredStageAt { get; set; }

    public string? ContactName { get; set; }

    public string? ContactEmail { get; set; }

    /// <summary>Same rule as the portal: null unless the stage is Rejected/Withdrawn-kind AND
    /// Company.ShowOutcomeReasonToCandidates is true.</summary>
    public string? OutcomeReasonName { get; set; }

    [Required]
    public List<CandidatePendingActionModel> PendingActions { get; set; } = [];
}
