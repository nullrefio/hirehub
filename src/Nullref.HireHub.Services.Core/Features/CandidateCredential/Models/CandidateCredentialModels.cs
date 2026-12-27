namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

/// <summary>What the wallet shows about a credential's dates, derived from <c>ExpiresOn</c> and never stored: no expiry date, valid, expiring (30 days or fewer left) or expired.
/// Explicit, never-reused values; serialized as the name.</summary>
public enum CredentialExpiryStateConstants
{
    /// <summary>The credential has no expiry date.</summary>
    NoExpiry = 0,

    /// <summary>More than 30 days left.</summary>
    Valid = 1,

    /// <summary>The expiry date is today or at most 30 days away.</summary>
    Expiring = 2,

    /// <summary>The expiry date has passed.</summary>
    Expired = 3,
}

/// <summary>One kind of document the wallet accepts (<c>GET candidate/credential-types</c>): what the details form must ask for.</summary>
public class CredentialTypeModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    [Required]
    public CredentialCategoryConstants Category { get; set; }

    [Required]
    public bool RequiresExpiry { get; set; }

    [Required]
    public bool RequiresNumber { get; set; }

    [Required]
    public bool RequiresIssuingState { get; set; }

    /// <summary>Days before the expiry date the candidate is reminded, largest first.</summary>
    [Required]
    public List<int> ReminderDays { get; set; } = [];

    /// <summary>Chunk 70: what the document proves for reports (competency, background check); null for most types. Set through <c>PUT credential-types/{id}/role</c>, not by the type's save model.</summary>
    public CredentialTypeRoleConstants? Role { get; set; }

    [Required]
    public bool IsActive { get; set; }
}

/// <summary>A document in a candidate's wallet, as the candidate sees it. The stored status plus the derived expiry state; the rejection reason only while rejected.
/// Never carries the storage id of the file: the file is only reachable through <c>.../{id}/file</c>.</summary>
public class CandidateCredentialModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }

    [Required]
    public Guid CredentialTypeId { get; set; }

    [Required]
    public string TypeName { get; set; } = string.Empty;

    [Required]
    public CredentialCategoryConstants Category { get; set; }

    public string? Number { get; set; }

    public string? IssuingState { get; set; }

    public DateOnly? IssuedOn { get; set; }

    public DateOnly? ExpiresOn { get; set; }

    [Required]
    public CandidateCredentialStatusConstants Status { get; set; }

    [Required]
    public CredentialExpiryStateConstants ExpiryState { get; set; }

    /// <summary>Whole days from today (UTC) to <c>ExpiresOn</c>; negative once expired; null without an expiry date.</summary>
    public int? DaysUntilExpiry { get; set; }

    /// <summary>Why staff rejected it; null unless <c>Status</c> is Rejected.</summary>
    public string? RejectionReason { get; set; }

    public DateTime? ReviewedAt { get; set; }

    [Required]
    public string FileName { get; set; } = string.Empty;

    [Required]
    public string ContentType { get; set; } = string.Empty;

    [Required]
    public long SizeBytes { get; set; }

    [Required]
    public CredentialUploadSourceConstants UploadedVia { get; set; }

    [Required]
    public DateTime CreatedAt { get; set; }

    [Required]
    public DateTime UpdatedAt { get; set; }

    /// <summary>The reviewer, shown to staff only; always null in the candidate's own wallet.</summary>
    public Guid? ReviewedByUserId { get; set; }

    public string? ReviewedByName { get; set; }
}

/// <summary>The details of a credential (create and update). The Requires* rules of the type are enforced by the service.</summary>
public class CredentialDetailsModel : AbstractValidatableModel, IModel
{
    [MaxLength(TenantDataContext.Entity.CandidateCredential.MaxLengthValues.Number)]
    public string? Number { get; set; }

    [MaxLength(TenantDataContext.Entity.CandidateCredential.MaxLengthValues.IssuingState)]
    public string? IssuingState { get; set; }

    public DateOnly? IssuedOn { get; set; }

    public DateOnly? ExpiresOn { get; set; }
}

/// <summary>A file to store: the client's name (metadata only), the content type it claims (checked against the bytes) and the bytes.</summary>
public class CredentialFileUploadModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(TenantDataContext.Entity.CandidateCredential.MaxLengthValues.FileName)]
    public string FileName { get; set; } = string.Empty;

    [Required]
    public string ContentType { get; set; } = string.Empty;

    [Required]
    public byte[] Content { get; set; } = [];
}

/// <summary><c>POST candidate/credentials</c> (multipart on the wire).</summary>
public class CreateCandidateCredentialModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid CredentialTypeId { get; set; }

    [Required]
    public CredentialDetailsModel Details { get; set; } = new();

    [Required]
    public CredentialFileUploadModel File { get; set; } = new();

    [Required]
    public CredentialUploadSourceConstants UploadedVia { get; set; } = CredentialUploadSourceConstants.Mobile;
}

/// <summary><c>PUT candidate/credentials/{id}</c> (multipart on the wire): new details, and optionally a replacement file. A changed file or expiry date sends the credential
/// back to Submitted (staff verify again) and restarts its expiry reminders.</summary>
public class UpdateCandidateCredentialModel : AbstractValidatableModel, IModel
{
    [Required]
    public CredentialDetailsModel Details { get; set; } = new();

    /// <summary>Null keeps the stored file.</summary>
    public CredentialFileUploadModel? File { get; set; }
}

/// <summary>A downloaded file: only ever returned through an authenticated endpoint that checked ownership (candidate) or ViewCandidates (staff, audited).</summary>
public class CredentialFileModel : IModel
{
    [Required]
    public string FileName { get; set; } = string.Empty;

    [Required]
    public string ContentType { get; set; } = string.Empty;

    [Required]
    public byte[] Bytes { get; set; } = [];
}

/// <summary><c>POST candidates/{id}/credentials/{credentialId}/reject</c>: the reason is shown to the candidate.</summary>
public class RejectCredentialModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(TenantDataContext.Entity.CandidateCredential.MaxLengthValues.RejectionReason)]
    public string Reason { get; set; } = string.Empty;

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if (string.IsNullOrWhiteSpace(Reason))
            yield return new ValidationResult("Say why the document is rejected, the candidate will read it.", [nameof(Reason)]);
    }
}

/// <summary>A tenant's wallet type as staff manage it (<c>POST/PUT credential-types</c>).</summary>
public class SaveCredentialTypeModel : AbstractValidatableModel, IModel
{
    [Required]
    [MaxLength(TenantDataContext.Entity.CredentialType.MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(TenantDataContext.Entity.CredentialType.MaxLengthValues.Description)]
    public string? Description { get; set; }

    [Required]
    public CredentialCategoryConstants Category { get; set; } = CredentialCategoryConstants.Other;

    [Required]
    public bool RequiresExpiry { get; set; }

    [Required]
    public bool RequiresNumber { get; set; }

    [Required]
    public bool RequiresIssuingState { get; set; }

    [Required]
    public List<int> ReminderDays { get; set; } = [];

    [Required]
    public bool IsActive { get; set; } = true;
}

/// <summary><c>PUT credential-types/{id}/role</c> (Chunk 70): sets what a credential type proves for the personnel-file completeness report, or clears it (null). Kept apart from <see cref="SaveCredentialTypeModel"/> so a
/// type update that omits the field cannot wipe the role.</summary>
public class SetCredentialTypeRoleModel : AbstractValidatableModel, IModel
{
    public CredentialTypeRoleConstants? Role { get; set; }
}
