using System.ComponentModel.DataAnnotations.Schema;
using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One audited action (TIER0-CHUNK3-SPEC.md §4/§3.8) — <b>append-only, hash-chained: never
/// updated, never deleted.</b> Same contract as TicketStageTransition/JobEvent, with one added
/// stake: a missing or altered row here also breaks every later row's hash verification, not
/// just the reporting it feeds.
///
/// SequenceNumber, not Id or OccurredAt, is the chain order — see the property doc comment.
/// IAuditService (Services.Core) is the only code that should ever write a row here; it computes
/// Hash/PreviousHash under a Postgres advisory lock so concurrent writers can't fork the chain.
/// </summary>
public class AuditEntry : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int RequestId = 100;
        public const int IpAddress = 64;
        public const int HashLength = 64;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    /// <summary>The true append order of the chain (Postgres GENERATED ALWAYS AS IDENTITY).
    /// Guid Id carries no order at all, and OccurredAt can collide under concurrent requests at
    /// the same millisecond — neither is reliable chain order, so this column exists purely to
    /// be one. Never settable by application code; EF/Postgres assign it on insert.
    ///
    /// [Required] here even though long is already CLR non-nullable: TenantDataContext/AGENTS.md
    /// ("Converted properties need [Required], not fluent .IsRequired()") documents that
    /// ContextBase.CreateMappings' nullability guard reads this data annotation directly rather
    /// than inferring from the CLR type or the fluent UseIdentityAlwaysColumn() configuration —
    /// without it, context construction throws ContextConfigurationException for every
    /// store-generated non-key column, not just this one.</summary>
    ///
    /// [DatabaseGenerated(Identity)] is load-bearing (2026-09-26): ContextBase.CreateMappings calls
    /// ValueGeneratedNever() on every non-key property that lacks it, which silently overrode the
    /// fluent UseIdentityAlwaysColumn() - EF then sent SequenceNumber = 0 on every insert and
    /// Postgres rejected it (428C9, GENERATED ALWAYS), so on a real database EVERY audited write
    /// failed (candidate create, stage moves, ...). The in-memory test provider never noticed.
    /// Found by running MockData against a real Postgres.
    [Required]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Indexed(name: "AuditEntrySequenceNumber", columnIndex: 0, isUnique: true)]
    public long SequenceNumber { get; internal set; }

    /// <summary>Who did it. Null only for a system-initiated action — nothing in this chunk
    /// writes a null ActorUserId yet, kept nullable for the same forward-compatibility reason as
    /// TicketStageTransition.ActorUserId.</summary>
    public Guid? ActorUserId { get; set; }

    /// <summary>Chunk 46d: the API token a machine write came in on (admin.api_token.id; no foreign key, that table is in
    /// another database). Null for every staff or public action and for every row written before the column existed.
    /// PART OF THE HASH INPUT, but only when set (or <see cref="ActorIntegrationClientId"/> is): see
    /// AuditEntryHasher, which keeps the hash of a row with both null byte-identical to the pre-46d format.</summary>
    public Guid? ActorApiTokenId { get; set; }

    /// <summary>Chunk 46d: the integration client behind <see cref="ActorApiTokenId"/> (a bare Guid, not a foreign key,
    /// because an audit row must outlive anything). Same hash rule as <see cref="ActorApiTokenId"/>.</summary>
    public Guid? ActorIntegrationClientId { get; set; }

    [Required]
    [Indexed(name: "AuditEntrySubjectTypeSubjectId", columnIndex: 0)]
    public AuditSubjectTypeConstants SubjectType { get; set; }

    [Required]
    [Indexed(name: "AuditEntrySubjectTypeSubjectId", columnIndex: 1)]
    public Guid SubjectId { get; set; }

    [Required]
    public AuditActionConstants Action { get; set; }

    [Required]
    public DataClassConstants DataClass { get; set; }

    [Required]
    public PurposeCodeConstants PurposeCode { get; set; }

    [Required]
    [Indexed(name: "AuditEntryOccurredAt", columnIndex: 0)]
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;

    /// <summary>HttpContext.TraceIdentifier of the request that produced this entry.</summary>
    [Required]
    [MaxLength(MaxLengthValues.RequestId)]
    public string RequestId { get; set; } = string.Empty;

    /// <summary>Indexed (TIER0-CHUNK22-SPEC.md §0 Decision 13) — the first consumer that
    /// needs "every row with this exact IP, recently" to be fast is
    /// ApplicationIntegrityService.EvaluateHeuristics' IP-velocity query. Additive; no other
    /// index on this entity changes.</summary>
    [Indexed]
    [MaxLength(MaxLengthValues.IpAddress)]
    public string? IpAddress { get; set; }

    [Required]
    public AuditResultConstants Result { get; set; }

    /// <summary>Hash of the previous row in this tenant's chain (by SequenceNumber). Null only
    /// for the very first row ever written in a fresh tenant schema.</summary>
    [MaxLength(MaxLengthValues.HashLength)]
    public string? PreviousHash { get; set; }

    /// <summary>SHA-256 of every column above (see IAuditService.Log), hex-encoded. Never
    /// settable by a caller outside IAuditService.
    ///
    /// [Required(AllowEmptyStrings = true)], not plain [Required]: IAuditService.Log's two-phase
    /// write inserts with Hash = string.Empty as a placeholder (SequenceNumber isn't known until
    /// after that first insert - see the service's own doc comment), and ContextBase.SetupSave()
    /// runs DataAnnotations validation before every SaveChangesAsync, including that first one.
    /// Plain [Required] rejects an empty string and made every Log() call throw
    /// ValidationException - caught by Services.Core.Tests (TIER0-CHUNK3-SPEC.md #10) the moment
    /// real tests exercised this path.</summary>
    [Required(AllowEmptyStrings = true)]
    [MaxLength(MaxLengthValues.HashLength)]
    public string Hash { get; set; } = string.Empty;
}
