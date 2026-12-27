using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// Catalog/metadata row — one per <see cref="PermissionConstants"/> member, seeded at
/// tenant-creation time (TenantSeedDataService). Authorization checks work against the enum
/// value itself (Role.Permissions / [HasPermission]), not this row — this table exists so the
/// UI has display names/descriptions/categories to render (CONVENTIONS.md §9).
/// </summary>
public class Permission : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int DisplayName = 150;
        public const int Description = 500;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [Indexed(isUnique: true)]
    public PermissionConstants Name { get; set; }

    [Required]
    [MaxLength(MaxLengthValues.DisplayName)]
    public string DisplayName { get; set; } = string.Empty;

    [MaxLength(MaxLengthValues.Description)]
    public string? Description { get; set; }

    [Required]
    public PermissionCategoryConstants Category { get; set; }
}
