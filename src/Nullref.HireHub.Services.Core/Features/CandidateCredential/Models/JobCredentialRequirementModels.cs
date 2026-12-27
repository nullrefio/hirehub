namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

/// <summary>Where one checklist item stands for the candidate (the candidate's best credential of the required type). Explicit, never-reused values; serialized as the name.</summary>
public enum CredentialChecklistStateConstants
{
    /// <summary>The candidate has no credential of this type.</summary>
    Missing = 0,

    /// <summary>Uploaded, waiting for staff. Counts as done.</summary>
    Submitted = 1,

    /// <summary>Staff verified it and it has not expired. Counts as done.</summary>
    Verified = 2,

    /// <summary>Staff rejected it (the reason is on the item). Not done: the candidate must upload it again.</summary>
    Rejected = 3,

    /// <summary>The newest usable credential of the type has passed its expiry date. Not done: the candidate must upload a renewal.</summary>
    Expired = 4,
}

/// <summary>One credential type a job asks for, as staff configure it (<c>GET/PUT jobs/{id}/credential-requirements</c>).</summary>
public class JobCredentialRequirementModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid CredentialTypeId { get; set; }

    [Required]
    public string TypeName { get; set; } = string.Empty;

    [Required]
    public CredentialCategoryConstants Category { get; set; }

    /// <summary>False means "nice to have": it is listed on the checklist but not counted in "N of M done".</summary>
    [Required]
    public bool IsRequired { get; set; }
}

/// <summary>One entry of the set a job's requirements are replaced with.</summary>
public class JobCredentialRequirementInputModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid CredentialTypeId { get; set; }

    [Required]
    public bool IsRequired { get; set; } = true;
}

/// <summary><c>PUT jobs/{id}/credential-requirements</c>: the complete set. Types left out are removed, new ones added, and a changed <c>IsRequired</c> updated; the empty list clears the requirements.</summary>
public class SetJobCredentialRequirementsModel : AbstractValidatableModel, IModel
{
    [Required]
    public List<JobCredentialRequirementInputModel> Items { get; set; } = [];
}

/// <summary>One line of a credential checklist (what the candidate's application detail and the recruiter's candidate card show).</summary>
public class CredentialChecklistItemModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid CredentialTypeId { get; set; }

    [Required]
    public string TypeName { get; set; } = string.Empty;

    [Required]
    public CredentialCategoryConstants Category { get; set; }

    [Required]
    public bool IsRequired { get; set; }

    [Required]
    public CredentialChecklistStateConstants State { get; set; }

    /// <summary>True for Submitted and Verified: the line is ticked. Missing, Rejected and Expired are not.</summary>
    [Required]
    public bool IsDone { get; set; }

    /// <summary>The wallet credential the state comes from; null when Missing. The app opens its detail (a rejected one is re-uploaded there).</summary>
    public Guid? CredentialId { get; set; }

    public DateOnly? ExpiresOn { get; set; }

    /// <summary>Whole days to <c>ExpiresOn</c> (negative once expired); null without an expiry date. A Verified item with few days left is shown as "Expiring".</summary>
    public int? DaysUntilExpiry { get; set; }

    /// <summary>Why staff rejected it; only when the state is Rejected.</summary>
    public string? RejectionReason { get; set; }
}

/// <summary>
/// A job's credential checklist for one candidate. The rule for "N of M done": M (<see cref="RequiredCount"/>) is the number of items the job marks required (nice-to-have items are listed but never counted);
/// N (<see cref="DoneCount"/>) is how many of those have a credential of that type that is Submitted or Verified and not expired (a rejected, expired or missing one is not done). A job with no requirements has an
/// empty list and zero counts, and the apps show no checklist at all.
/// </summary>
public class CredentialChecklistModel : AbstractValidatableModel, IModel
{
    /// <summary>Required items first, then nice-to-have, each group in the order of the wallet's type picker.</summary>
    [Required]
    public List<CredentialChecklistItemModel> Items { get; set; } = [];

    /// <summary>M: required items.</summary>
    [Required]
    public int RequiredCount { get; set; }

    /// <summary>N: required items that are done (Submitted or Verified, not expired).</summary>
    [Required]
    public int DoneCount { get; set; }

    /// <summary>Required items staff have verified (a subset of <see cref="DoneCount"/>): what a recruiter cares about.</summary>
    [Required]
    public int VerifiedCount { get; set; }
}
