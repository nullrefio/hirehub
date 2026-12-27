using System.ComponentModel;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Models;

/// <summary>What a marker on a timeline bar marks (Chunk 54b). Value enum (CONVENTIONS.md A3), explicit and never reused; serialized as the name.</summary>
public enum AssignmentMarkerKindConstants
{
    [Display(Name = "Credential expiry")]
    [Description("A credential of the clinician expires on this day, inside the bar (from the 53b expiry radar)")]
    CredentialExpiry = 0,

    [Display(Name = "Job start")]
    [Description("The start date of the job, shown on a bar that has not started yet")]
    JobStart = 1,
}

/// <summary>
/// One marker on a bar: a credential that expires inside the assignment (a red diamond) or the job's start date on a Scheduled bar. It names the credential type and the date, never a document number,
/// issuing state or file. Response-only.
/// </summary>
public class AssignmentTimelineMarkerModel : IModel
{
    [Required]
    public AssignmentMarkerKindConstants Kind { get; set; }

    [Required]
    public DateOnly Date { get; set; }

    /// <summary>The credential type name ("BLS") or "Job start".</summary>
    [Required]
    public string Label { get; set; } = string.Empty;

    /// <summary>Whole days from the marker date to the last day of the bar ("BLS expires Nov 20, 6 weeks before the end"). Null for a job start.</summary>
    public int? DaysBeforeEnd { get; set; }

    /// <summary>True when the credential expiry date is before today: it already lapsed while the clinician is on the assignment.</summary>
    [Required]
    public bool IsExpired { get; set; }

    public Guid? CredentialId { get; set; }
}

/// <summary>
/// One assignment drawn as a bar (Chunk 54b). <see cref="EndDate"/> is the last day worked, inclusive. When the assignment was extended, <see cref="OriginalEndDate"/> is the end date before the first extension,
/// so the part after it is the "extension tail"; when it was ended early, <see cref="PlannedEndDate"/> is the end it was due to have. No rate or amount is part of this model, whatever the caller's
/// permissions; the one money-derived field is <see cref="MarginBand"/> (a word, Chunk 62a), and it is null for a caller without ViewRates. Response-only.
/// </summary>
public class AssignmentTimelineBarModel : IModel
{
    [Required]
    public Guid AssignmentId { get; set; }

    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    public string? Facility { get; set; }

    public string? Shift { get; set; }

    [Required]
    public DateOnly StartDate { get; set; }

    [Required]
    public DateOnly EndDate { get; set; }

    /// <summary>Scheduled, Active, Completed, Ended early or (Chunk 67a) Cancelled: a cancelled assignment never ran, is drawn hollow and carries no markers.</summary>
    [Required]
    public AssignmentStatusConstants Status { get; set; }

    /// <summary>For an assignment ended early: the end date it was due to have before it was cut short. Null otherwise.</summary>
    public DateOnly? PlannedEndDate { get; set; }

    /// <summary>Chunk 67a: who called it off (a cancelled or ended-early bar); null otherwise and on rows from before the chunk.</summary>
    public AssignmentCancelledByConstants? CancelledBy { get; set; }

    /// <summary>Chunk 67a: the name of the reason it was called off; null when none was recorded.</summary>
    public string? CancellationReasonName { get; set; }

    /// <summary>The end date before the first extension; null when the assignment was never extended. The days after it, up to <see cref="EndDate"/>, are the extension tail.</summary>
    public DateOnly? OriginalEndDate { get; set; }

    [Required]
    public int ExtensionCount { get; set; }

    /// <summary>Chunk 62a: how thin or fat the assignment's margin is (Thin, Healthy, Strong) on the day closest to today inside its dates, from the rates in force that day. Null for a caller without the ViewRates permission, and when the assignment has no bill rate. Drawn as a word as well as a colour.</summary>
    public MarginBandConstants? MarginBand { get; set; }

    /// <summary>The job's recruiter, else the person the application is assigned to; used for the "by recruiter" swimlanes.</summary>
    public Guid? RecruiterUserId { get; set; }

    public string? RecruiterName { get; set; }

    /// <summary>True when the caller holds EditCandidates and the assignment is not ended early, so dragging the end of the bar may offer the extend dialog. The server still checks on save.</summary>
    [Required]
    public bool CanExtend { get; set; }

    /// <summary>Credential expiries inside the bar (live bars only) and the job start of a Scheduled bar, oldest first.</summary>
    [Required]
    public List<AssignmentTimelineMarkerModel> Markers { get; set; } = [];
}

/// <summary>One clinician's row: every one of their assignments that touches the window, oldest start first. Name only: no contact details, no demographic data. Response-only.</summary>
public class AssignmentTimelineRowModel : IModel
{
    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public List<AssignmentTimelineBarModel> Bars { get; set; } = [];
}

/// <summary>A recruiter the timeline can be filtered or grouped by.</summary>
public class AssignmentTimelineRecruiterModel : IModel
{
    [Required]
    public Guid UserId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// <c>GET assignments/timeline</c> (Chunk 54b): one row per clinician with a bar per assignment and the markers on it. <see cref="From"/> to <see cref="To"/> is the window that was used (both inclusive); the
/// answer holds every assignment that overlaps it. <see cref="Facilities"/> and <see cref="Recruiters"/> list what the caller may filter by inside that window (before the filters). Response-only.
/// </summary>
public class AssignmentTimelineModel : IModel
{
    /// <summary>The UTC date the "today" line and the derived statuses use.</summary>
    [Required]
    public DateOnly Today { get; set; }

    [Required]
    public DateOnly From { get; set; }

    [Required]
    public DateOnly To { get; set; }

    [Required]
    public List<AssignmentTimelineRowModel> Rows { get; set; } = [];

    [Required]
    public List<string> Facilities { get; set; } = [];

    [Required]
    public List<AssignmentTimelineRecruiterModel> Recruiters { get; set; } = [];

    /// <summary>The answer was cut at the row or bar cap (see the limits in AssignmentTimelineRules); narrow the window or filter.</summary>
    [Required]
    public bool Truncated { get; set; }

    /// <summary>Credential markers come from the expiry radar, which looks ahead a fixed number of days: the last day it covers. A bar that runs past it has no markers beyond it.</summary>
    [Required]
    public DateOnly MarkerHorizonEnd { get; set; }

    /// <summary>The expiry radar itself was cut at its own safety cap, so some markers may be missing.</summary>
    [Required]
    public bool MarkersMayBeIncomplete { get; set; }
}
