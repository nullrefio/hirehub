namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// One company colour rule for the board (Chunk 52d): "a card that matches this saved view gets this colour". Used when
/// Company.BoardCardColorMode is Rules: the rules are tried in <see cref="Ordinal"/> order and the first whose saved view matches the
/// card wins; a card that matches none stays neutral. At most 10 rows; <see cref="Ordinal"/> is unique (declared in the configuration).
/// Only a saved view with ShareScope Tenant may be used, because a private view would colour other people's boards. The saved view is
/// referenced with Restrict, so deleting a view a rule uses is refused (409) instead of silently removing the rule.
/// Write only through IBoardColorRuleService.
/// </summary>
public class BoardCardColorRule : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int ColorKey = 20;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    public Guid SavedViewId { get; set; }

    public virtual SavedView? SavedView { get; set; }

    /// <summary>A palette key (BoardColorPalette), never a free colour.</summary>
    [Required]
    [MaxLength(MaxLengthValues.ColorKey)]
    public string ColorKey { get; set; } = string.Empty;

    /// <summary>Position in the evaluation order, 0-based and unique. The first match by ordinal wins.</summary>
    [Required]
    public int Ordinal { get; set; }
}
