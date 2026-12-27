namespace Nullref.HireHub.Services.Core.Features.Integration.Utilities;

/// <summary>
/// The safety rules for the roles an integration may hand out (M20, INTEGRATION-API-SPEC.md 6.7). A client's push can only ever give a user a
/// role that staff mapped for that client, and a role holding an administrative permission can never be mapped or granted this way, whatever the
/// client sends, so a compromised or careless board cannot make itself (or anyone) an administrator. The same set also protects the people who
/// already are administrators: the integration cannot rename, re-role or deactivate a user who holds one of these permissions.
/// </summary>
public static class IntegrationUserRoleRules
{
    /// <summary>Permissions that administer the account or expose sensitive data wholesale. A role containing any of them is not grantable by an integration.</summary>
    public static readonly IReadOnlySet<PermissionConstants> PrivilegedPermissions = new HashSet<PermissionConstants>
    {
        PermissionConstants.ManageUsers,
        PermissionConstants.ManageRoles,
        PermissionConstants.ManageCompanySettings,
        PermissionConstants.ManagePipelines,
        PermissionConstants.ManageCustomFields,
        PermissionConstants.ManageAutomations,
        PermissionConstants.ManageRecordRetention,
        PermissionConstants.ManageApplicationIntegrity,
        PermissionConstants.ManageOutcomeReasons,
        PermissionConstants.ViewAuditLog,
        PermissionConstants.ViewDemographicAggregates,
        PermissionConstants.ViewConfidentialJobs,
        PermissionConstants.ViewConfidentialFields,
    };

    /// <summary>The built-in, non-editable role a user gets when the client names no role and staff set no default: view and move candidates, no administration.</summary>
    public const string FallbackRoleName = "Manager";

    public static bool IsPrivileged(IEnumerable<PermissionConstants> permissions) => permissions.Any(PrivilegedPermissions.Contains);

    public static bool IsPrivileged(TenantDataContext.Entity.Role role) => IsPrivileged(role.Permissions);
}
