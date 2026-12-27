namespace Nullref.HireHub.Services.Core.Features.UserAccount.Utilities;

/// <summary>The union of the permissions of every role of an ACTIVE user, read from a given tenant context. Shared by
/// <c>UserAccountService.GetEffectivePermissions</c> (the caller's ambient tenant) and the mobile staff login/refresh, which open
/// the tenant context themselves because the tenant is only known once the credentials or the refresh token are checked.
/// <para>The built-in Admin role (named "Admin", not editable) always holds EVERY permission, whatever its stored list says: a permission added after a tenant was
/// provisioned (for example ViewRates) therefore reaches existing tenants' administrators without a data migration. Other roles are exactly what they store.</para></summary>
public static class UserPermissionResolver
{
    /// <summary>The name <c>TenantSeedDataService</c> gives the built-in administrator role.</summary>
    public const string BuiltInAdminRoleName = "Admin";

    public static async Task<HashSet<PermissionConstants>> Resolve(TenantDataContext.TenantDataContext context, Guid userId)
    {
        var user = await context.UserAccount.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId && x.IsActive);
        if (user == null || user.RoleList.Count == 0)
            return [];

        var roles = await context.Role.AsNoTracking().Where(x => user.RoleList.Contains(x.Id)).ToListAsync();
        if (roles.Any(x => x.Name == BuiltInAdminRoleName && !x.IsEditable))
            return Enum.GetValues<PermissionConstants>().ToHashSet();

        return roles.SelectMany(x => x.Permissions).ToHashSet();
    }
}
