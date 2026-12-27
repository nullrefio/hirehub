namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>The "objectives + qualifications, agreed by HM + recruiter + coordinator" artifact
/// FEATURES.md §5.1's structured-hiring-chain diagram nests everything else under.
/// TIER0-CHUNK11-SPEC.md §0 Decision 2 deliberately left this out of scope and attached
/// Scorecard directly to Job instead; this entity is the deferred piece, built independently.
/// Non-blocking (TIER0-CHUNK19-SPEC.md §0 Decision 2) — nothing else in this codebase reads it or
/// depends on it existing or being signed off.</summary>
public class JobKickoff : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(isUnique: true)]
    public Guid JobId { get; set; }

    /// <summary>Free text, internal-only — deliberately distinct from Job.Description, which is
    /// candidate-facing (TIER0-CHUNK19-SPEC.md §0 Decision 8).</summary>
    [Required]
    [MaxLengthUnbounded]
    public string Objectives { get; set; } = string.Empty;

    [Required]
    [MaxLengthUnbounded]
    public string Qualifications { get; set; } = string.Empty;

    /// <summary>Set once, by whoever holds JobRoleConstants.HiringManager on this Job at the time
    /// they call SignAsHiringManager — first qualifying signer wins, the slot then rejects
    /// further attempts (Decision 4). Null means not yet signed; may stay null indefinitely if no
    /// HiringManager JobRoleActor exists yet (Decision 5) — this is not an error state.</summary>
    public DateTime? HiringManagerApprovedAt { get; set; }
    public Guid? HiringManagerApprovedByUserId { get; set; }

    public DateTime? RecruiterApprovedAt { get; set; }
    public Guid? RecruiterApprovedByUserId { get; set; }

    public DateTime? CoordinatorApprovedAt { get; set; }
    public Guid? CoordinatorApprovedByUserId { get; set; }

    public virtual Job? Job { get; set; }
}
