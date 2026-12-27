using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>A tenant-defined extra field. Values live on Ticket.CustomFieldValues, a single
/// jsonb dictionary keyed by this entity's Id (CONVENTIONS.md A2) — NOT a CustomFieldValue EAV
/// table, which was deleted in Chunk 1 (this comment used to say otherwise; corrected per
/// TIER0-CHUNK2-SPEC.md §2 point 3, found stale while touching this file for IsConfidential).</summary>
public class CustomField : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 150;
        public const int GhostText = 200;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public CustomFieldTypeConstants Type { get; set; }

    [Required]
    public bool IsRequired { get; set; }

    [Required]
    public int DisplayOrder { get; set; }

    /// <summary>Field-level confidentiality (FEATURES.md §3.6, TIER0-CHUNK2-SPEC.md). True
    /// strips this field's value out of Ticket.CustomFieldValues for any caller without
    /// ViewConfidentialFields, tenant-wide — no job-scoped fallback, unlike Job.IsConfidential.
    /// The general mechanism only; which fields a tenant actually marks confidential (salary
    /// expectations, etc.) is a tenant/product decision, not this chunk's.</summary>
    [Required]
    public bool IsConfidential { get; set; }

    /// <summary>Optional placeholder ("ghost text") shown greyed out in the field's input while
    /// it is empty (custom-field editor preview, ticket detail, career-site application form).
    /// Null/absent means no placeholder. Real nullable column, not part of any jsonb blob.
    /// Only meaningful for text-like types (Text, Multiline, Numeric).</summary>
    [MaxLength(MaxLengthValues.GhostText)]
    public string? GhostText { get; set; }
}
