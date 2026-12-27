namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A reusable offer-letter template — Subject/Body checked against OfferLetterTokens (its own
/// allow-list, deliberately separate from Chunk 9's EmailTemplateTokens — TIER0-CHUNK11B-SPEC.md
/// §0 Decision 6). Version increments on every Update (Decision 7) so a later reader can tell
/// which version a given Offer was extended from, even though the actual rendered text is frozen
/// onto the Offer row itself, not re-derived from this row's current content.
/// </summary>
public class OfferLetterTemplate : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 200;
        public const int Subject = 300;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    [Indexed(isUnique: true)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [MaxLength(MaxLengthValues.Subject)]
    public string Subject { get; set; } = string.Empty;

    [Required]
    [MaxLengthUnbounded]
    public string Body { get; set; } = string.Empty;

    [Required]
    public int Version { get; set; } = 1;
}
