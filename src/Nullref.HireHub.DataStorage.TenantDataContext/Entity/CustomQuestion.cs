namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A free-form question attached to an InterviewKit. ScorecardAttributeId is optional
/// (TIER0-CHUNK11-SPEC.md §0 Decision 10) — a purely free-form question (e.g. "what's your
/// overall take on culture fit for this specific team") is a real, common case that doesn't
/// require an attribute link that doesn't exist yet.
/// </summary>
public class CustomQuestion : AuditableEntityBase
{
    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed]
    public Guid InterviewKitId { get; set; }

    [Required]
    [MaxLengthUnbounded]
    public string Text { get; set; } = string.Empty;

    /// <summary>Optional (Decision 10) — null for a purely free-form question.</summary>
    public Guid? ScorecardAttributeId { get; set; }

    public virtual InterviewKit? InterviewKit { get; set; }

    public virtual ScorecardAttribute? ScorecardAttribute { get; set; }
}
