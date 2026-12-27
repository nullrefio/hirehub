using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// Maps an integration client's own id for a candidate (later also an application) to the HireHub row it means
/// (Chunk 46d, INTEGRATION-API-SPEC.md 5.4). Jobs do not use it: a job has exactly one owner, so its id lives on the Job.
/// Candidates need it because one person can be referenced by many clients (board A's "c-1" and board B's "9912" are
/// the same HireHub Candidate). Unique per (<see cref="IntegrationClientId"/>, <see cref="EntityType"/>,
/// <see cref="ExternalId"/>) and indexed by (<see cref="EntityType"/>, <see cref="LocalId"/>) - see
/// ExternalReferenceConfiguration. <see cref="LocalId"/> is deliberately not a foreign key (it points at a
/// different table per <see cref="EntityType"/>).
///
/// A client sees a Candidate ONLY through its own reference, and only what THIS client sent
/// (<see cref="ClientProfile"/>): the Candidate row is shared and last write wins, so reading it back would show a
/// client another client's (or a recruiter's) fields. Write only through IIntegrationCandidateService.
/// </summary>
public class ExternalReference : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int ExternalId = 100;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>The client whose id this is. Restrict: clients are never deleted.</summary>
    [Required]
    public Guid IntegrationClientId { get; set; }

    public virtual IntegrationClient? IntegrationClient { get; set; }

    [Required]
    [Indexed(name: "ExternalReferenceEntityTypeLocalId", columnIndex: 0)]
    public ExternalEntityTypeConstants EntityType { get; set; }

    /// <summary>The client's id: 1-100 characters from A-Z a-z 0-9 . _ : - , compared CASE-SENSITIVELY (the
    /// column has the built-in "C" collation, like Job.ExternalId, because the tenant-wide collation is case-insensitive).</summary>
    [Required]
    [MaxLength(MaxLengthValues.ExternalId)]
    public string ExternalId { get; set; } = string.Empty;

    /// <summary>The HireHub Guid this reference points at (a Candidate id for <see cref="ExternalEntityTypeConstants.Candidate"/>).</summary>
    [Required]
    [Indexed(name: "ExternalReferenceEntityTypeLocalId", columnIndex: 1)]
    public Guid LocalId { get; set; }

    /// <summary>The client's own "last modified" time of its last accepted write. A later write carrying an older
    /// <c>sourceUpdatedAt</c> is ignored (200, <c>applied: false</c>); kept when a write omits it.</summary>
    public DateTime? SourceUpdatedAt { get; set; }

    /// <summary>What THIS client last sent for the candidate (name, email, phone) and the resume it uploaded. This is what
    /// GET /candidates/{externalId} returns, never the shared Candidate row. Null for an Application reference; a User reference keeps name, email, phone, title and roles.</summary>
    public ExternalReferenceProfile? ClientProfile { get; set; }
}

/// <summary>The persisted shape of <see cref="ExternalReference.ClientProfile"/>: a plain POCO declared here (CONVENTIONS.md A11),
/// never sent over the wire.</summary>
[ModelIgnore]
public class ExternalReferenceProfile
{
    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string? Email { get; set; }

    public string? Phone { get; set; }

    /// <summary>Chunk 68a: the home city THIS client last sent (null when it never did). Personal data, ZIP + city + state only; not what the Candidate holds now.</summary>
    public string? HomeCity { get; set; }

    /// <summary>Chunk 68a: the home state code THIS client last sent.</summary>
    public string? HomeState { get; set; }

    /// <summary>Chunk 68a: the home ZIP THIS client last sent, normalised.</summary>
    public string? HomePostalCode { get; set; }

    /// <summary>File name of the resume THIS client uploaded (null when it never did). Not what the Candidate holds now.</summary>
    public string? ResumeFileName { get; set; }

    // ---- User references (M20): what THIS client last sent for one of its staff users. ----

    /// <summary>Job title the client sent for the user (User references only).</summary>
    public string? Title { get; set; }

    /// <summary>The client's own role keys for the user, as sent (User references only).</summary>
    public List<string>? ExternalRoles { get; set; }

    /// <summary>True while the CLIENT's account is switched off by integration (DELETE or <c>isActive: false</c>). Only an integration
    /// deactivation can be undone by the integration: a user an administrator disabled in HireHub stays disabled.</summary>
    public bool DeactivatedByIntegration { get; set; }

    /// <summary>The client's own view of the user's state (User references only); the HireHub account may differ (an administrator can disable it).</summary>
    public bool? IsActive { get; set; }
}
