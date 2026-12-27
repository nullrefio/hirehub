using Nullref.HireHub.DataStorage.AdminDataContext.Entity;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.UserAccount.Services;

/// <summary>
/// Creates a UserAccount inside a tenant's own schema AND its matching UserMapping row in the
/// Admin DB, with the SAME UserId (per the brief). This is the one operation TenantProvisioningService
/// (the very first/admin user of a brand-new tenant) and UserAccountService (inviting a user into
/// an existing tenant) both need — factored out here rather than duplicated inline in both
/// services, so "how a HireHub user gets created" has exactly one implementation.
///
/// A plain static helper rather than a DI service: it takes the caller's already-open
/// TenantDataContext/AdminDataContext directly (both services already have both via ServiceBase/
/// AdminServiceBase) instead of resolving its own — same contexts, same unit of work, no extra
/// DbContext instances opened.
/// </summary>
public static class TenantUserProvisioning
{
    /// <summary>Does NOT call SaveChangesAsync on either context — the caller controls when the
    /// two writes (or, for TenantProvisioningService, the Company row alongside them) actually
    /// commit. Both entities are attached/tracked and ready to save.</summary>
    public static TenantDataContext.Entity.UserAccount CreateUser(
        TenantDataContextType tenantContext,
        AdminDataContextType adminContext,
        Guid tenantId,
        string email,
        string firstName,
        string lastName,
        string password,
        List<Guid> roleList)
        => Build(tenantContext, adminContext, tenantId, email, firstName, lastName, PasswordHasher.Hash(password), roleList);

    /// <summary>The account of a user who has no password yet (M20: a user an integration creates). It cannot sign in until the person
    /// chooses one through the emailed set-password link (StaffPasswordService). Same two rows as <see cref="CreateUser(TenantDataContextType, AdminDataContextType, Guid, string, string, string, string, List{Guid})"/>.</summary>
    public static TenantDataContext.Entity.UserAccount CreateUserWithoutPassword(
        TenantDataContextType tenantContext,
        AdminDataContextType adminContext,
        Guid tenantId,
        string email,
        string firstName,
        string lastName,
        List<Guid> roleList)
        => Build(tenantContext, adminContext, tenantId, email, firstName, lastName, null, roleList);

    private static TenantDataContext.Entity.UserAccount Build(
        TenantDataContextType tenantContext,
        AdminDataContextType adminContext,
        Guid tenantId,
        string email,
        string firstName,
        string lastName,
        string? passwordHash,
        List<Guid> roleList)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();

        var user = new TenantDataContext.Entity.UserAccount
        {
            Email = normalizedEmail,
            FirstName = firstName.Trim(),
            LastName = lastName.Trim(),
            IsActive = true,
            RoleList = roleList,
            PasswordHash = passwordHash,
        };
        tenantContext.UserAccount.Add(user);

        adminContext.UserMapping.Add(new UserMapping(user.UserId)
        {
            TenantId = tenantId,
            Email = normalizedEmail,
        });

        return user;
    }
}
