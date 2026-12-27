using System.ComponentModel;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

/// <summary>
/// Why one required credential does not count as ready for a ticket (Chunk 53a). Value enum (CONVENTIONS.md A3), explicit and never reused; serialized as the name.
/// When the candidate has several credentials of the type, the one closest to ready decides (Unverified, then ExpiresBeforeEnd, then Expired, then Missing).
/// </summary>
public enum CredentialReadinessReasonConstants
{
    [Display(Name = "Missing")]
    [Description("The candidate has no usable credential of this type (none uploaded, or only rejected ones)")]
    Missing = 0,

    [Display(Name = "Expired")]
    [Description("Every credential of this type has expired on the day the check is made for (the job's start date, or today)")]
    Expired = 1,

    [Display(Name = "Unverified")]
    [Description("A credential of this type is uploaded but staff have not verified it yet")]
    Unverified = 2,

    [Display(Name = "Expires before the end")]
    [Description("The verified credential is valid at the start but expires before the job's duration is over")]
    ExpiresBeforeEnd = 3,
}

/// <summary>One required credential that is not ready for a ticket.</summary>
public class CredentialReadinessMissingModel : IModel
{
    [Required]
    public Guid TypeId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public CredentialReadinessReasonConstants Reason { get; set; }
}

/// <summary>
/// How ready one ticket's candidate is for the job's required credentials (Chunk 53a). <see cref="Required"/> counts the requirements the job marks required
/// (nice-to-have ones are never counted); <see cref="Satisfied"/> is how many of them are ready. A requirement is ready when the candidate (found by email, one wallet
/// per person) holds a Verified credential of the type that is not expired on the day checked and, when the job has a duration, does not expire before the job ends.
/// It states no document number, state or file: only the type names and the reasons. Response-only.
/// </summary>
public class CredentialReadinessModel : IModel
{
    [Required]
    public int Required { get; set; }

    [Required]
    public int Satisfied { get; set; }

    [Required]
    public List<CredentialReadinessMissingModel> Missing { get; set; } = [];
}

/// <summary>One line of the ticket drawer's "Credentials for this job" checklist.</summary>
public class CredentialReadinessItemModel : IModel
{
    [Required]
    public Guid TypeId { get; set; }

    [Required]
    public string Name { get; set; } = string.Empty;

    /// <summary>False for a nice-to-have item: listed, never counted.</summary>
    [Required]
    public bool IsRequired { get; set; }

    [Required]
    public bool IsReady { get; set; }

    /// <summary>Why it is not ready; null exactly when <see cref="IsReady"/> is true.</summary>
    public CredentialReadinessReasonConstants? Reason { get; set; }

    /// <summary>The expiry date of the credential the line is judged by; null when there is none or it does not expire.</summary>
    public DateOnly? ExpiresOn { get; set; }

    /// <summary>Where the requirement comes from (Chunk 57c): the job itself, its facility or its client. The drawer says so, so the recruiter knows whose item to chase.</summary>
    [Required]
    public CredentialRequirementSourceConstants Source { get; set; }
}

/// <summary><c>GET tickets/{id}/credential-readiness</c>: the whole checklist behind the card's "n/m ready" pill, with the dates it was judged against.</summary>
public class TicketCredentialChecklistModel : IModel
{
    [Required]
    public Guid TicketId { get; set; }

    [Required]
    public int Required { get; set; }

    [Required]
    public int Satisfied { get; set; }

    /// <summary>The day the credentials must be valid on: the job's start date when it is still ahead, otherwise today.</summary>
    [Required]
    public DateOnly CheckedOn { get; set; }

    /// <summary>The day the job ends (start plus its duration in weeks); null when the job has no duration. A credential expiring before it is "Expires before the end".</summary>
    public DateOnly? JobEndsOn { get; set; }

    /// <summary>Required items first, then nice-to-have, each in the wallet's type order. Empty when the job has no credential requirements.</summary>
    [Required]
    public List<CredentialReadinessItemModel> Items { get; set; } = [];
}
