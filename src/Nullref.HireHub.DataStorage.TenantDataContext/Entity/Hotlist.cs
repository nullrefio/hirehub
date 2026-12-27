using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A named, hand-kept list of candidates, jobs or client contacts (Chunk 59b, AGENCY-WORKFLOW-PLAN.md): "Hot ICU RNs - available Nov". Membership is static, unlike a <see cref="SavedView"/> (a stored filter that
/// re-runs). It reuses the saved view's share scope: Private is the owner's alone, Tenant lets everyone in the tenant open it; only the owner edits, reorders, adds to, removes from, shares or deletes it (the same
/// ownership rule as a saved view). The name is unique per owner (the tenant-wide case-insensitive collation makes the check case-insensitive; the service answers 409 <c>hotlist_name_taken</c>). Write only through
/// IHotlistService; its items are removed with it.
/// </summary>
public class Hotlist : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 120;
        public const int Description = 1000;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(MaxLengthValues.Description)]
    public string? Description { get; set; }

    /// <summary>The staff account (UserAccount.UserId, a bare Guid like every other actor column) that owns the list.</summary>
    [Required]
    public Guid OwnerUserId { get; set; }

    [Required]
    public SavedViewShareScopeConstants ShareScope { get; set; } = SavedViewShareScopeConstants.Private;

    public virtual List<HotlistItem> Items { get; set; } = [];
}
