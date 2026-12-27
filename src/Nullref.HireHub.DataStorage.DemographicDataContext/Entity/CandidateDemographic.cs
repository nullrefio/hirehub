using System.ComponentModel.DataAnnotations;
using Nullref.EFCore.Extensions;
using Nullref.EFCore.Extensions.Attributes;
using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.DemographicDataContext.Entity;

/// <summary>
/// A candidate's voluntary self-identification responses (TIER0-CHUNK3-SPEC.md §5, FEATURES.md
/// §8.4). Segregation contract, all load-bearing:
///
/// - Lives in its own per-tenant Postgres SCHEMA (d_{tenantId:N} - see
///   DemographicDataContext.SchemaNameFor), a different schema from Candidate/Ticket/Job, via a
///   completely separate DbContext.
/// - CandidateId is a plain, UNCONSTRAINED Guid - deliberately NOT a foreign key. EF Core cannot
///   declare one across two DbContexts/schemas anyway, which is exactly the "no foreign key
///   reachable from any recruiting-role view" property FEATURES.md §8.4 asks for - this gets it
///   for free rather than having to build it.
/// - Reachable ONLY through Services.Core's IDemographicDataService, which is deliberately kept
///   outside the ordinary ServiceBase/IServiceConfiguration hierarchy - no service that only
///   takes IServiceConfiguration has a constructor path to DemographicDataContextType at all.
/// - Every read/write through IDemographicDataService is written to the tenant schema's
///   AuditEntry log (IAuditService) - see that service's own doc comment.
///
/// What this does NOT deliver (TIER0-CHUNK3-SPEC.md §0, said here too so a future reader of just
/// this file doesn't assume otherwise): no per-tenant ENCRYPTION KEY exists for this schema -
/// nothing in this codebase does encryption at rest or key management of any kind. This is
/// structural and permission-level segregation only, not cryptographic segregation. Real EEO
/// self-identification data should not go into this store in production before encryption at
/// rest is designed and reviewed by someone with the authority to accept that risk.
///
/// ResponsesJson/ResponseState/FormVersion are a deliberately simplified stand-in for the full
/// versioned, jurisdiction-scoped self-identification form system FEATURES.md §8.4 describes
/// (per-question response states, pre-/post-offer phase, versioned form definitions) - that is
/// ordinary, reversible feature work for a later chunk once Opening/jurisdiction data exists to
/// key it off; this entity ships the hard-to-reverse enclave architecture only.
/// </summary>
public class CandidateDemographic : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int FormVersion = 50;
    }

    /// <summary>1:1 on Candidate.Id (FEATURES.md §9's PK-reuse exception,
    /// same pattern as UserAccount.UserId/UserMapping.UserId) - it IS the key, not a foreign
    /// key. internal set, no [Required]: EF Core key properties don't take data annotations.</summary>
    public CandidateDemographic() { }

    /// <summary>Sets CandidateId via a public constructor rather than a public setter, matching
    /// the established pattern for internal-set PK properties (e.g. AdminDataContext.Tenant's
    /// Tenant(Guid id) constructor) - Services.Core is a different assembly than this entity's,
    /// so it cannot use the internal setter directly.</summary>
    public CandidateDemographic(Guid candidateId) : this() => CandidateId = candidateId;

    [PrimaryKeyExtended(clustered: false)]
    public Guid CandidateId { get; internal set; }

    /// <summary>The candidate's self-identification answers, opaque to this schema - same jsonb
    /// pattern already established for Ticket.CustomFieldValues. Null until the candidate has
    /// responded at all. [MaxLengthUnbounded]: ContextBase.CreateMappings requires every string
    /// property to carry [MaxLength]/[MaxLengthUnbounded] (TenantDataContext/AGENTS.md's
    /// nullability-guard note documents the sibling case of this same validator) - unbounded
    /// because arbitrary-length jsonb free text, not a fixed-width column.</summary>
    [MaxLengthUnbounded]
    public string? ResponsesJson { get; set; }

    [Required]
    public DemographicResponseStateConstants ResponseState { get; set; } = DemographicResponseStateConstants.NotPresented;

    /// <summary>Free-text stand-in for the versioned form system this chunk defers - not
    /// validated against anything yet.</summary>
    [MaxLength(MaxLengthValues.FormVersion)]
    public string? FormVersion { get; set; }

    /// <summary>When ResponseState last moved to Answered or Declined.</summary>
    public DateTime? CollectedAt { get; set; }
}
