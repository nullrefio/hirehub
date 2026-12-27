using Nullref.HireHub.DataStorage.Domain.Types;

namespace Nullref.HireHub.DataStorage.TenantDataContext.Entity;

/// <summary>
/// A named bundle of permissions. Permissions is a JSON list column of PermissionConstants
/// values, NOT a join table (CONVENTIONS.md §9). Three default roles (Admin, Recruiter,
/// Manager) are seeded per-tenant by TenantSeedDataService; IsEditable=false marks the
/// built-in ones as non-deletable/non-renamable from the UI.
/// </summary>
public class Role : AuditableEntityBase
{
    public readonly struct MaxLengthValues
    {
        public const int Name = 150;
    }

    [PrimaryKeyExtended(clustered: false)]
    public Guid Id { get; internal set; } = Guid.NewGuid();

    [Required]
    [MaxLength(MaxLengthValues.Name)]
    [IncludeFullTextSearch]
    public string Name { get; set; } = string.Empty;

    [Required]
    public List<PermissionConstants> Permissions { get; set; } = [];

    [Required]
    public bool IsEditable { get; set; } = true;
}
