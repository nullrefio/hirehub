using Nullref.HireHub.Services.Core.Features.UserAccount.Models;

namespace Nullref.HireHub.Services.Core.Features.UserAccount.Utilities;

/// <summary>Database-entity-to-UI-model conversions used by the UserAccount feature's services.</summary>
public static class Extensions
{
    public static UserAccountModel ToModel(this TenantDataContext.Entity.UserAccount entity) => new()
    {
        UserId = entity.UserId,
        Email = entity.Email,
        FirstName = entity.FirstName,
        LastName = entity.LastName,
        IsActive = entity.IsActive,
        RoleList = entity.RoleList,
    };
}
