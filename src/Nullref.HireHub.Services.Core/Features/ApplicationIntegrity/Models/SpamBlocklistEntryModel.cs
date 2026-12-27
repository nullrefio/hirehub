namespace Nullref.HireHub.Services.Core.Features.ApplicationIntegrity.Models;

/// <summary>An admin spam-blocklist entry (TIER0-CHUNK22-SPEC.md §0 Decisions 8/9).</summary>
public class SpamBlocklistEntryModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid Id { get; set; }
    [Required]
    public SpamBlocklistEntryTypeConstants Type { get; set; }
    [Required]
    public string Value { get; set; } = string.Empty;
    public string? Notes { get; set; }
    [Required]
    public Guid AddedByUserId { get; set; }
}

public class SaveSpamBlocklistEntryModel : AbstractValidatableModel, IModel
{
    [Required]
    public SpamBlocklistEntryTypeConstants Type { get; set; }
    [Required]
    public string Value { get; set; } = string.Empty;
    public string? Notes { get; set; }
}
