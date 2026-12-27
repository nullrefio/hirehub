using System.ComponentModel.DataAnnotations;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Integration.Models;

/// <summary>
/// The profile fields of one candidate write (INTEGRATION-API-SPEC.md 6.4; on the wire, the item of <c>POST /candidates:batch</c>,
/// see <see cref="BatchIntegrationCandidateItemModel"/>): a FULL replace of the profile fields the client owns, last write wins across
/// clients (owner decision 2026-09-29). A phone left out does not clear the number HireHub holds.
/// <see cref="Email"/> is required here (unlike staff-created candidates): it is how one person is recognised across
/// clients. <see cref="SourceUpdatedAt"/> is kept when omitted.
/// </summary>
public class UpsertIntegrationCandidateModel : AbstractValidatableModel, IModel
{
    public const int NameMaxLength = DataStorage.TenantDataContext.Entity.Candidate.MaxLengthValues.FirstName;
    public const int EmailMaxLength = DataStorage.TenantDataContext.Entity.Candidate.MaxLengthValues.Email;
    public const int PhoneMaxLength = DataStorage.TenantDataContext.Entity.Candidate.MaxLengthValues.Phone;

    [Required]
    [System.ComponentModel.Description("Required, up to 100 characters.")]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("Required, up to 100 characters.")]
    public string LastName { get; set; } = string.Empty;
    /// <summary>Required for integration candidates. Matched to an existing HireHub candidate after trimming and lower-casing.</summary>
    [Required]
    [System.ComponentModel.Description("Required, up to 300 characters. Used to match the person to other records (trimmed, compared case-insensitively). Changing it to an address that is already another HireHub candidate's is 409 email_belongs_to_another_candidate.")]
    public string Email { get; set; } = string.Empty;
    [System.ComponentModel.Description("Up to 40 characters. Leaving it out does not clear the number HireHub already holds.")]
    public string? Phone { get; set; }
    /// <summary>The client's own last-modified time. A write older than the stored value is ignored (200, <c>applied: false</c>).</summary>
    [System.ComponentModel.Description("When the person last changed in YOUR system (UTC); an older write is ignored (200, applied: false).")]
    public DateTime? SourceUpdatedAt { get; set; }

    /// <summary>Chunk 68a: the person's home city (no street address is ever accepted or stored).</summary>
    [System.ComponentModel.Description("Optional, up to 100 characters. Leaving it out does not clear what HireHub holds.")]
    public string? HomeCity { get; set; }
    [System.ComponentModel.Description("Optional. A two-letter US state code (50 states and DC), any case. Leaving it out does not clear what HireHub holds.")]
    public string? HomeState { get; set; }
    [System.ComponentModel.Description("Optional. 5 digits or ZIP+4 (97201 or 97201-1234). HireHub derives the ZIP centre from it for distances and maps; a ZIP it does not recognise is kept without one. Leaving it out does not clear what HireHub holds.")]
    public string? HomePostalCode { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // [Required] (base) reports a missing or whitespace-only first name, last name and email.
        foreach (var result in base.Validate(validationContext))
            yield return result;

        if ((FirstName?.Trim().Length ?? 0) > NameMaxLength)
            yield return Length(nameof(FirstName), NameMaxLength);
        if ((LastName?.Trim().Length ?? 0) > NameMaxLength)
            yield return Length(nameof(LastName), NameMaxLength);

        var email = Email?.Trim();
        if (!string.IsNullOrEmpty(email))
        {
            if (email.Length > EmailMaxLength)
                yield return Length(nameof(Email), EmailMaxLength);
            else if (!new EmailAddressAttribute().IsValid(email))
                yield return new ValidationResult("email must be a valid email address.", [nameof(Email)]);
        }

        if ((Phone?.Trim().Length ?? 0) > PhoneMaxLength)
            yield return Length(nameof(Phone), PhoneMaxLength);

        foreach (var result in HomeLocationRules.Validate(HomeCity, HomeState, HomePostalCode, nameof(HomeCity), nameof(HomeState), nameof(HomePostalCode)))
            yield return result;
    }

    private static ValidationResult Length(string member, int max)
        => new($"{member} must be {max} characters or fewer.", [member]);
}

/// <summary>
/// A candidate as one integration client sees it (INTEGRATION-API-SPEC.md 6.4): the <c>candidate</c> of an item of
/// <c>POST /candidates:batch</c> and of <c>POST /candidates:resumes</c>, and the response of <c>GET /candidates/{externalId}</c>. The profile fields, <see cref="HasResume"/> and
/// <see cref="ResumeFileName"/> are what THIS client last sent (kept on its ExternalReference), never the shared HireHub
/// Candidate row: that row is last-write-wins across clients and recruiter-editable, so reading it back would leak another
/// client's fields (spec "Never exposed": no client sees what another sent). <c>GET</c> also lists THIS client's applications of
/// the candidate (Chunk 46e).
/// </summary>
public class IntegrationCandidateModel : AbstractValidatableModel, IModel
{
    /// <summary>HireHub's id for the person.</summary>
    [Required]
    [System.ComponentModel.Description("HireHub's id for the person.")]
    public Guid CandidateId { get; set; }
    [Required]
    [System.ComponentModel.Description("Your id for the person.")]
    public string ExternalId { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("As your client last sent it.")]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("As your client last sent it.")]
    public string LastName { get; set; } = string.Empty;
    [System.ComponentModel.Description("As your client last sent it.")]
    public string? Email { get; set; }
    [System.ComponentModel.Description("As your client last sent it; null when you never sent one.")]
    public string? Phone { get; set; }
    [System.ComponentModel.Description("As your client last sent it; null when you never sent one.")]
    public string? HomeCity { get; set; }
    [System.ComponentModel.Description("As your client last sent it; null when you never sent one.")]
    public string? HomeState { get; set; }
    [System.ComponentModel.Description("As your client last sent it (normalised); null when you never sent one.")]
    public string? HomePostalCode { get; set; }

    /// <summary>True only on the write that linked this client's id to a person HireHub already had (matched by email);
    /// false on every later call and on GET.</summary>
    [Required]
    [System.ComponentModel.Description("On a first write: true when the email matched a candidate HireHub already had (nothing new was created).")]
    public bool MatchedExisting { get; set; }
    /// <summary>True when this write created the client's reference (the batch item status is then <c>Created</c>): either a new HireHub candidate
    /// or a match to an existing one (see <see cref="MatchedExisting"/>).</summary>
    [Required]
    [System.ComponentModel.Description("True when this write was your first for this id (the batch item status is Created).")]
    public bool Created { get; set; }
    /// <summary>False only when a write was ignored because its <c>sourceUpdatedAt</c> is older than the stored one; true
    /// everywhere else (including GETs).</summary>
    [Required]
    [System.ComponentModel.Description("False when the write was ignored because its sourceUpdatedAt was older than the stored one.")]
    public bool Applied { get; set; } = true;
    /// <summary>Whether THIS client has uploaded a resume.</summary>
    [Required]
    [System.ComponentModel.Description("Whether YOUR client uploaded a resume.")]
    public bool HasResume { get; set; }
    /// <summary>File name of the resume this client uploaded.</summary>
    [System.ComponentModel.Description("The file name of the resume your client uploaded.")]
    public string? ResumeFileName { get; set; }
    /// <summary>When this client's link or profile last changed.</summary>
    [Required]
    [System.ComponentModel.Description("UTC.")]
    public DateTime UpdatedAt { get; set; }

    /// <summary>The applications THIS client submitted for the candidate (oldest first), as <c>GET /applications/{externalId}</c>
    /// describes them: filled by <c>GET /candidates/{externalId}</c> only; null on the results of the writes. Applications a
    /// recruiter, the career site or another client created are never listed.</summary>
    [System.ComponentModel.Description("GET only: this client's applications for the person, oldest first. Left out of the write results.")]
    public List<IntegrationApplicationModel>? Applications { get; set; }
}

/// <summary>One resume file, handed to the service's single-candidate building block (<c>IIntegrationCandidateService.UploadResume</c>).</summary>
public class UploadIntegrationCandidateResumeModel : AbstractValidatableModel, IModel
{
    [Required]
    public byte[] FileBytes { get; set; } = [];
    /// <summary>The name the client gave the file (only its base name is kept).</summary>
    [Required]
    public string FileName { get; set; } = string.Empty;
    /// <summary>The part's Content-Type header.</summary>
    public string? ContentType { get; set; }
}

/// <summary>One item of <c>POST /candidates:batch</c>: the candidate's own external id and the profile fields.</summary>
public class BatchIntegrationCandidateItemModel : UpsertIntegrationCandidateModel
{
    [Required]
    [System.ComponentModel.Description("Your id for the person: 1 to 100 characters from A-Z, a-z, 0-9, '.', '_', ':' and '-', case-sensitive.")]
    public string ExternalId { get; set; } = string.Empty;
}

/// <summary>The body of <c>POST /candidates:batch</c>: up to <see cref="MaxItems"/> candidates, each created or updated as the profile rules say
/// (matched to an existing HireHub candidate by email on a first write, last write wins, a payload older than the stored <c>sourceUpdatedAt</c>
/// is ignored), looked up and written together. Writing candidates is only possible through this route; there is no single-candidate write.</summary>
public class BatchUpsertIntegrationCandidatesModel : AbstractValidatableModel, IModel
{
    public const int MaxItems = 250;

    [Required]
    [System.ComponentModel.Description("1 to 250 candidates. Items are independent: one that fails does not stop or undo the others.")]
    public List<BatchIntegrationCandidateItemModel> Items { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // Only the envelope is validated here; every item is validated on its own so that one bad item cannot refuse the whole batch.
        if (Items == null || Items.Count == 0)
            yield return new ValidationResult("items must hold at least one candidate.", [nameof(Items)]);
        else if (Items.Count > MaxItems)
            yield return new ValidationResult($"items may hold at most {MaxItems} candidates.", [nameof(Items)]);
        else if (Items.Any(x => x == null))
            yield return new ValidationResult("items must not contain null.", [nameof(Items)]);
    }
}

/// <summary>One item of <c>POST /candidates:unlink</c>.</summary>
public class IntegrationCandidateActionItemModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("Your id for the person.")]
    public string ExternalId { get; set; } = string.Empty;
}

/// <summary>The body of <c>POST /candidates:unlink</c>: up to <see cref="MaxItems"/> candidates whose link to this client is removed.</summary>
public class IntegrationCandidateActionBatchModel : AbstractValidatableModel, IModel
{
    public const int MaxItems = 250;

    [Required]
    [System.ComponentModel.Description("1 to 250 items. Items are independent: one that fails does not stop or undo the others.")]
    public List<IntegrationCandidateActionItemModel> Items { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Items == null || Items.Count == 0)
            yield return new ValidationResult("items must hold at least one candidate.", [nameof(Items)]);
        else if (Items.Count > MaxItems)
            yield return new ValidationResult($"items may hold at most {MaxItems} candidates.", [nameof(Items)]);
        else if (Items.Any(x => x == null))
            yield return new ValidationResult("items must not contain null.", [nameof(Items)]);
    }
}

/// <summary>One resume of <c>POST /candidates:resumes</c>, paired with its candidate by the controller (the n-th <c>externalIds</c> value with the n-th file).</summary>
public class UploadIntegrationCandidateResumeItemModel
{
    public string ExternalId { get; set; } = string.Empty;
    public byte[] FileBytes { get; set; } = [];
    /// <summary>The name the client gave the file (only its base name is kept).</summary>
    public string FileName { get; set; } = string.Empty;
    /// <summary>The part's Content-Type header.</summary>
    public string? ContentType { get; set; }
    /// <summary>Set by the controller for a file over <see cref="Nullref.HireHub.Services.Core.Features.Application.Utilities.ResumeUploadConstraints.MaxBytes"/>, whose content it did not read
    /// into memory: the item fails with 413 <c>payload_too_large</c> and the rest of the request carries on.</summary>
    public bool TooLarge { get; set; }
}

/// <summary>The upload of <c>POST /candidates:resumes</c>, built by the controller from the repeated <c>externalIds</c> and <c>files</c> form fields.</summary>
public class UploadIntegrationCandidateResumesModel : AbstractValidatableModel, IModel
{
    /// <summary>At most this many files per request.</summary>
    public const int MaxItems = 20;

    public List<UploadIntegrationCandidateResumeItemModel> Items { get; set; } = [];

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Items == null || Items.Count == 0)
            yield return new ValidationResult("files must hold at least one resume.", ["files"]);
        else if (Items.Count > MaxItems)
            yield return new ValidationResult($"files may hold at most {MaxItems} resumes.", ["files"]);
        else if (Items.Any(x => x == null))
            yield return new ValidationResult("files must not contain null.", ["files"]);
    }
}

/// <summary>The outcome of one item of <c>POST /candidates:batch</c>, <c>:unlink</c> or <c>:resumes</c>.</summary>
public class IntegrationCandidateBatchItemResultModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("The external id of the item (as sent; empty when the item had none).")]
    public string ExternalId { get; set; } = string.Empty;
    [Required]
    [System.ComponentModel.Description("Created (your first write for this id), Updated (an update, an unlink or a stored resume), Ignored (a sourceUpdatedAt older than the stored one) or Failed.")]
    public IntegrationBatchItemStatusConstants Status { get; set; }
    [System.ComponentModel.Description("The candidate after the write (the stored view for an ignored item); left out for a failed item and for an unlink.")]
    public IntegrationCandidateModel? Candidate { get; set; }
    [System.ComponentModel.Description("Why the item failed; left out otherwise.")]
    public IntegrationBatchErrorModel? Error { get; set; }
}

/// <summary>The answer of <c>POST /candidates:batch</c>, <c>:unlink</c> and <c>:resumes</c>: always 200 once the envelope is valid, one result per item in the order sent.</summary>
public class IntegrationCandidateBatchResultModel : AbstractValidatableModel, IModel
{
    [Required]
    [System.ComponentModel.Description("One result per item, in the order sent.")]
    public List<IntegrationCandidateBatchItemResultModel> Items { get; set; } = [];
    [Required]
    [System.ComponentModel.Description("How many items were created, updated or ignored as stale.")]
    public int Succeeded { get; set; }
    [Required]
    [System.ComponentModel.Description("How many items failed.")]
    public int Failed { get; set; }
}
