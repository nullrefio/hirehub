using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// An effective-dated retention duration for a category of record (TIER0-CHUNK21-SPEC.md §0
/// Decision 10/11, FEATURES.md §8.1 — "model them as effective-dated policy objects... never
/// hard-code... a retention period"). Reuses JobRecruiterHistory/CandidateSourceHistory's own
/// ValidFrom/ValidTo shape verbatim (TIER0-CHUNK4-SPEC.md) rather than inventing a new pattern:
/// at most one row per RecordClass has ValidTo == null (the current row), closed and replaced by
/// RecordKeepingService.SetRetentionPolicy rather than edited in place, so a decision made under
/// an old policy stays justifiable against the policy as it stood then.
/// </summary>
public class RetentionPolicy : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Basis = 300;
        public const int Jurisdiction = 100;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    public RecordClassConstants RecordClass { get; set; }

    [Required]
    public int DurationDays { get; set; }

    /// <summary>Free-text legal citation, e.g. "29 CFR 1602.14" — same free-text-citation
    /// shape TIER0-CHUNK18/20-SPEC.md's own decisions cite real regulations in prose, not a
    /// structured/validated field.</summary>
    [Required]
    [MaxLength(MaxLengthValues.Basis)]
    public string Basis { get; set; } = string.Empty;

    /// <summary>Captured per FEATURES.md §8.1's own schema, NOT matched against anything —
    /// no jurisdiction rules engine exists in this codebase (TIER0-CHUNK21-SPEC.md §0
    /// Decision 11, FEATURES.md §8.3). A tenant-wide single duration is used regardless of
    /// this field's value until that engine exists.</summary>
    [MaxLength(MaxLengthValues.Jurisdiction)]
    public string? Jurisdiction { get; set; }

    [Required]
    public Guid SetByUserId { get; set; }

    [Required]
    public DateTime ValidFrom { get; set; }

    /// <summary>Null == the current row. Same effective-dated shape as JobRecruiterHistory/
    /// CandidateSourceHistory (TIER0-CHUNK4-SPEC.md) — closed and replaced, never edited in
    /// place, so a decision made under an old policy stays justifiable against the policy as
    /// it stood then.</summary>
    public DateTime? ValidTo { get; set; }
}
