using Nullref.HireHub.Services.Core.Features.Role.Models;

namespace Nullref.HireHub.Services.Core.Features.Role.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the Role feature's services.</summary>
public static class Extensions
{
    public static RoleModel ToModel(this TenantDataContext.Entity.Role entity) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        Permissions = entity.Permissions,
        IsEditable = entity.IsEditable,
    };
}
