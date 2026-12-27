using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.Referral.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

/// <summary>One page of candidates (<c>GET recruiter/candidates</c>). No total is counted (a count over the whole table is what makes a search slow):
/// <see cref="HasMore"/> says whether another page follows.</summary>
public class RecruiterCandidatePageModel : AbstractValidatableModel, IModel
{
    [Required]
    public List<RecruiterCandidateListItemModel> Items { get; set; } = [];

    [Required]
    public int Page { get; set; }

    [Required]
    public int PageSize { get; set; }

    [Required]
    public bool HasMore { get; set; }
}

/// <summary>A candidate row of the search.</summary>
public class RecruiterCandidateListItemModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string FullName { get; set; } = string.Empty;

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? Source { get; set; }

    [Required]
    public List<string> Tags { get; set; } = [];

    /// <summary>The candidate's most recent applications (at most 3) that the caller may see: job and stage, for the row's subtitle.</summary>
    [Required]
    public List<RecruiterApplicationSummaryModel> Applications { get; set; } = [];
}

/// <summary>An application in short.</summary>
public class RecruiterApplicationSummaryModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    [Required]
    public string StageName { get; set; } = string.Empty;

    [Required]
    public StageKindConstants StageKind { get; set; }
}

/// <summary>The candidate card (<c>GET recruiter/candidates/{id}</c>): everything the screen needs in one response.</summary>
public class RecruiterCandidateCardModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    public string LastName { get; set; } = string.Empty;

    [Required]
    public string FullName { get; set; } = string.Empty;

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? Source { get; set; }

    [Required]
    public List<string> Tags { get; set; } = [];

    /// <summary>The specialty of the job of the candidate's most recent application the caller may see; null when it has none.</summary>
    public string? Specialty { get; set; }

    [Required]
    public DateTime CreatedAt { get; set; }

    /// <summary>The applications the caller may see (confidential jobs they cannot see are left out), newest first.</summary>
    [Required]
    public List<RecruiterTicketCardModel> Applications { get; set; } = [];

    /// <summary>The resume on file: name and kind, never a link (the file is only served by <c>GET recruiter/candidates/{id}/resume</c>).</summary>
    [Required]
    public RecruiterResumeInfoModel Resume { get; set; } = new();

    /// <summary>The newest notes and logged contacts (see <see cref="NotesTotal"/> for how many there are).</summary>
    [Required]
    public List<RecruiterNoteModel> Notes { get; set; } = [];

    [Required]
    public int NotesTotal { get; set; }

    /// <summary>When the most recent call, text or email was logged; null when none was.</summary>
    public DateTime? LastContactAt { get; set; }

    /// <summary>The reasons the candidate can be rejected with.</summary>
    [Required]
    public List<RecruiterRejectReasonModel> RejectReasons { get; set; } = [];

    /// <summary>The candidate's availability and preferences with "Last confirmed" (read-only); <c>Exists</c> false when the candidate never filled it in.</summary>
    [Required]
    public CandidateAvailabilityModel Availability { get; set; } = new();

    /// <summary>The credential checklist ("2 of 5 done") of each open application (Active or OnHold stage) whose job asks for credentials, in the order of <see cref="Applications"/>.</summary>
    [Required]
    public List<RecruiterApplicationChecklistModel> Checklists { get; set; } = [];

    /// <summary>The applications of the card's <see cref="Applications"/> that came through a candidate's referral link (phase 3): who referred them and how far it got; newest first.</summary>
    [Required]
    public List<RecruiterReferralModel> Referrals { get; set; } = [];
}

/// <summary>The credential checklist of one application on the candidate card: the same list the candidate sees, with the verified count recruiters care about.</summary>
public class RecruiterApplicationChecklistModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public Guid JobId { get; set; }

    [Required]
    public string JobTitle { get; set; } = string.Empty;

    [Required]
    public CredentialChecklistModel Checklist { get; set; } = new();
}

/// <summary>What is known about a candidate's resume.</summary>
public class RecruiterResumeInfoModel : AbstractValidatableModel, IModel
{
    [Required]
    public bool HasResume { get; set; }

    public string? FileName { get; set; }

    /// <summary>The MIME type the file will be served with (from the file name's extension); null without a resume.</summary>
    public string? ContentType { get; set; }
}

/// <summary>A note or a logged contact of the card and the timeline.</summary>
public class RecruiterNoteModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public CandidateNoteKindConstants Kind { get; set; }

    [Required]
    public string Body { get; set; } = string.Empty;

    public CandidateContactOutcomeConstants? Outcome { get; set; }

    public int? DurationSeconds { get; set; }

    [Required]
    public Guid AuthorUserId { get; set; }

    public string? AuthorName { get; set; }

    [Required]
    public DateTime CreatedAt { get; set; }
}

/// <summary>The body of <c>POST recruiter/candidates/{id}/notes</c>.</summary>
public class MobileAddNoteModel : AbstractValidatableModel, IModel
{
    public const int MaxBodyLength = 4000;

    [Required]
    public string Body { get; set; } = string.Empty;

    /// <summary>Note (typed, the default) or VoiceNote (dictated on the device: only the transcript is sent, the audio never leaves the phone).</summary>
    public CandidateNoteKindConstants Kind { get; set; } = CandidateNoteKindConstants.Note;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (Kind is not (CandidateNoteKindConstants.Note or CandidateNoteKindConstants.VoiceNote))
            yield return new ValidationResult("Kind must be Note or VoiceNote.", [nameof(Kind)]);

        if (string.IsNullOrWhiteSpace(Body))
            yield return new ValidationResult("Body is required.", [nameof(Body)]);
        else if (Body.Trim().Length > MaxBodyLength)
            yield return new ValidationResult($"Body must be {MaxBodyLength} characters or fewer.", [nameof(Body)]);
    }
}

/// <summary>The body of <c>POST recruiter/candidates/{id}/contact-log</c>: the sheet that opens when the app returns from the dialer or the SMS app.</summary>
public class MobileContactLogModel : AbstractValidatableModel, IModel
{
    public const int MaxNoteLength = 4000;
    public const int MaxDurationSeconds = 24 * 60 * 60;

    /// <summary>Call, Text or Email.</summary>
    [Required]
    public CandidateNoteKindConstants Kind { get; set; }

    [Required]
    public CandidateContactOutcomeConstants Outcome { get; set; }

    /// <summary>An optional note; without one the entry reads "Call: Connected".</summary>
    public string? Note { get; set; }

    /// <summary>How long the call lasted, when the app knows.</summary>
    public int? DurationSeconds { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (Kind is not (CandidateNoteKindConstants.Call or CandidateNoteKindConstants.Text or CandidateNoteKindConstants.Email))
            yield return new ValidationResult("Kind must be Call, Text or Email.", [nameof(Kind)]);

        if (!Enum.IsDefined(Outcome))
            yield return new ValidationResult("Outcome is not a known outcome.", [nameof(Outcome)]);

        if (Note != null && Note.Trim().Length > MaxNoteLength)
            yield return new ValidationResult($"Note must be {MaxNoteLength} characters or fewer.", [nameof(Note)]);

        if (DurationSeconds is < 0 or > MaxDurationSeconds)
            yield return new ValidationResult($"DurationSeconds must be between 0 and {MaxDurationSeconds}.", [nameof(DurationSeconds)]);
    }
}

/// <summary>What a timeline entry is.</summary>
public enum RecruiterTimelineKindConstants
{
    /// <summary>The candidate was added to HireHub.</summary>
    Created = 0,

    /// <summary>The candidate applied to a job (a ticket's first placement).</summary>
    Applied = 1,

    /// <summary>A ticket moved to another stage.</summary>
    StageChanged = 2,

    /// <summary>A free-text note.</summary>
    Note = 3,

    /// <summary>A logged call.</summary>
    Call = 4,

    /// <summary>A logged text.</summary>
    Text = 5,

    /// <summary>An email logged by hand.</summary>
    EmailLogged = 6,

    /// <summary>A voice note.</summary>
    VoiceNote = 7,

    /// <summary>An email sent from HireHub (a <c>TicketEmail</c>).</summary>
    EmailSent = 8,

    /// <summary>A message the candidate wrote.</summary>
    MessageFromCandidate = 9,

    /// <summary>A message staff wrote to the candidate.</summary>
    MessageToCandidate = 10,
}

/// <summary>One page of a candidate's timeline, newest first.</summary>
public class RecruiterTimelineModel : AbstractValidatableModel, IModel
{
    [Required]
    public List<RecruiterTimelineItemModel> Items { get; set; } = [];

    [Required]
    public int Page { get; set; }

    [Required]
    public int PageSize { get; set; }

    [Required]
    public bool HasMore { get; set; }
}

/// <summary>One entry of the timeline.</summary>
public class RecruiterTimelineItemModel : AbstractValidatableModel, IModel
{
    [Required]
    public RecruiterTimelineKindConstants Kind { get; set; }

    [Required]
    public DateTime OccurredAt { get; set; }

    /// <summary>The one-line text, for example "Moved to Phone screen on Staff Nurse".</summary>
    [Required]
    public string Title { get; set; } = string.Empty;

    /// <summary>The note, the email subject or a preview of the message. A message of a conversation the caller is not in has none.</summary>
    public string? Detail { get; set; }

    public Guid? JobId { get; set; }

    public string? JobTitle { get; set; }

    public Guid? TicketId { get; set; }

    public Guid? ActorUserId { get; set; }

    public string? ActorName { get; set; }

    public CandidateContactOutcomeConstants? Outcome { get; set; }

    public int? DurationSeconds { get; set; }
}
