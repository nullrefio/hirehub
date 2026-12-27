using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>An admin-curated denylist entry that hard-blocks the anonymous public application
/// path (TIER0-CHUNK22-SPEC.md §0 Decisions 8/9, FEATURES.md §5.10). Checked only by
/// AnonymousApplicationService.Submit — never TicketService.Create (Decision 10). Value is
/// normalized to lowercase at write time (ApplicationIntegrityService.AddBlocklistEntry);
/// compared with a plain, case-insensitive equality check at read time — no wildcard/regex
/// matching this chunk (Decision 8's own "smallest concrete thing" restraint).</summary>
public class SpamBlocklistEntry : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Value = 300;
        public const int Notes = 500;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(name: "SpamBlocklistEntryTypeValue", columnIndex: 0, isUnique: true)]
    public SpamBlocklistEntryTypeConstants Type { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.Value)]
    [Indexed(name: "SpamBlocklistEntryTypeValue", columnIndex: 1, isUnique: true)]
    public string Value { get; set; } = string.Empty;

    /// <summary>Optional free-text context for whoever added this entry — e.g. "chargeback fraud
    /// ring, reported by Acme Corp support 2026-09".</summary>
    [MaxLength(MaxLengthValues.Notes)]
    public string? Notes { get; set; }

    [Required]
    public Guid AddedByUserId { get; set; }
}
