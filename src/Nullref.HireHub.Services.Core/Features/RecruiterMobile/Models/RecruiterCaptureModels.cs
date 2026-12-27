namespace Nullref.HireHub.Services.Core.Features.RecruiterMobile.Models;

/// <summary>The scanned CV the app uploads (multipart in the controller, bytes here).</summary>
public class CaptureFileModel
{
    public string FileName { get; set; } = string.Empty;

    public byte[] Content { get; set; } = [];
}

/// <summary>An existing candidate of the agency with the same email as the draft.</summary>
public class CaptureDuplicateModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string FullName { get; set; } = string.Empty;
}

/// <summary>The draft <c>POST recruiter/candidates/capture</c> returns: what the parser read (all of it editable in the review screen), the key of the stored file the confirm call refers to, and the existing
/// candidate with the same email when there is one.</summary>
public class CaptureDraftModel : AbstractValidatableModel, IModel
{
    /// <summary>Opaque key of the stored CV; send it back to <c>capture/confirm</c> to keep the file as the candidate's resume.</summary>
    [Required]
    public string CaptureKey { get; set; } = string.Empty;

    [Required]
    public string FileName { get; set; } = string.Empty;

    /// <summary>False when the engine found nothing (a scanned image without OCR, an unreadable file): the review screen is then an empty form.</summary>
    [Required]
    public bool Parsed { get; set; }

    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? Specialty { get; set; }

    public int? YearsExperience { get; set; }

    public CaptureDuplicateModel? Duplicate { get; set; }
}

/// <summary><c>POST recruiter/candidates/capture/confirm</c>: the reviewed details. With <see cref="JobId"/> the candidate is also added to that job as an application with source "Event".</summary>
public class CaptureConfirmModel : AbstractValidatableModel, IModel
{
    /// <summary>From the draft; null to create the candidate without a resume.</summary>
    public string? CaptureKey { get; set; }

    public string? FileName { get; set; }

    [Required]
    [MaxLength(TenantDataContext.Entity.Candidate.MaxLengthValues.FirstName)]
    public string FirstName { get; set; } = string.Empty;

    [Required]
    [MaxLength(TenantDataContext.Entity.Candidate.MaxLengthValues.LastName)]
    public string LastName { get; set; } = string.Empty;

    [MaxLength(TenantDataContext.Entity.Candidate.MaxLengthValues.Email)]
    public string? Email { get; set; }

    [MaxLength(TenantDataContext.Entity.Candidate.MaxLengthValues.Phone)]
    public string? Phone { get; set; }

    /// <summary>Kept as a tag on the candidate (a candidate has no specialty field).</summary>
    [MaxLength(80)]
    public string? Specialty { get; set; }

    /// <summary>Where it was met ("Nurse expo, Dallas"): saved as the candidate's first note.</summary>
    [MaxLength(1000)]
    public string? Note { get; set; }

    /// <summary>Also apply the candidate to this job (source "Event").</summary>
    public Guid? JobId { get; set; }

    /// <summary>Set after a 409 <c>duplicate_candidate</c> to say "yes, this is that person": the existing candidate is used (their details are not overwritten) instead of creating a second one.</summary>
    public Guid? ExistingCandidateId { get; set; }
}

public class CaptureResultModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid CandidateId { get; set; }

    [Required]
    public string FullName { get; set; } = string.Empty;

    /// <summary>False when the details were added to the existing candidate (<c>ExistingCandidateId</c>).</summary>
    [Required]
    public bool CandidateCreated { get; set; }

    /// <summary>The application (ticket) for the job; null when no job was given.</summary>
    public Guid? ApplicationId { get; set; }

    /// <summary>True when a job was given but the candidate already had a live application for it (no second one is made; <see cref="ApplicationId"/> is that one).</summary>
    [Required]
    public bool AlreadyApplied { get; set; }
}
