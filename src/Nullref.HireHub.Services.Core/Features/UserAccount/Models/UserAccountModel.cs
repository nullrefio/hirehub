namespace Nullref.HireHub.Services.Core.Features.UserAccount.Models;

public class UserAccountModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid UserId { get; set; }
    [Required]
    public string Email { get; set; } = string.Empty;
    [Required]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    public string LastName { get; set; } = string.Empty;
    [Required]
    public bool IsActive { get; set; }
    public List<Guid> RoleList { get; set; } = [];
}

/// <summary>The minimal id/name shape GET /users/directory returns — deliberately never
/// Email/RoleList/IsActive, unlike UserAccountModel, since this endpoint is gated on
/// ViewKanbanBoard (not ManageUsers) and must not leak anything beyond what a board-capable
/// user already sees on tickets/history.</summary>
public class UserDirectoryEntryModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid UserId { get; set; }
    [Required]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    public string LastName { get; set; } = string.Empty;
}

/// <summary>Inviting a user into an existing tenant — creates the UserAccount + matching Admin
/// DB UserMapping row (TenantUserProvisioning.CreateUser), same as the tenant's first admin
/// user gets at signup (TenantProvisioningService).</summary>
public class CreateUserAccountModel : AbstractValidatableModel, IModel
{
    [Required]
    public string Email { get; set; } = string.Empty;
    [Required]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    public string LastName { get; set; } = string.Empty;
    [Required]
    public string Password { get; set; } = string.Empty;
    public List<Guid> RoleList { get; set; } = [];
}

/// <summary>Editing an existing user (name, active flag, role assignment). Email and password
/// are intentionally not editable here — email is the UserMapping federation key (changing it
/// is a separate, more careful operation) and password changes belong to the Auth feature, not
/// user administration.</summary>
public class UpdateUserAccountModel : AbstractValidatableModel, IModel
{
    [Required]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    public string LastName { get; set; } = string.Empty;
    [Required]
    public bool IsActive { get; set; }
    public List<Guid> RoleList { get; set; } = [];
}

/// <summary>The caller editing their own display name and start page (`PUT /users/me`). Only those: roles,
/// active flag and email stay under ManageUsers (`PUT /users/{id}`) so this self-service route
/// can never be used to escalate privileges. <see cref="LandingPage"/> is optional (Chunk 55a): null leaves it unchanged,
/// so a client that only knows the name keeps working.</summary>
public class UpdateCurrentUserModel : AbstractValidatableModel, IModel
{
    [Required]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    public string LastName { get; set; } = string.Empty;
    public StaffLandingPageConstants? LandingPage { get; set; }
}

/// <summary>The calling user's own profile + effective permissions, per `GET /users/me` — the
/// frontend needs this because JWTs carry only UserId/Email (see TokenService), never roles or
/// permissions, so there is no way to gate client-side routes/UI without asking the API who the
/// caller actually is once federated into a tenant.</summary>
public class CurrentUserModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid UserId { get; set; }
    [Required]
    public string Email { get; set; } = string.Empty;
    [Required]
    public string FirstName { get; set; } = string.Empty;
    [Required]
    public string LastName { get; set; } = string.Empty;
    [Required]
    public Guid TenantId { get; set; }
    /// <summary>The caller's own tenant's public slug (Admin DB's Tenant.Slug, joined by
    /// UserContextService.TenantId) -- lets the Angular app build a public link
    /// (/scheduling/{tenantSlug}/{token} etc.) for ANY authenticated staff member, without
    /// requiring ManageCompanySettings (which GET /company is gated behind). See
    /// UserAccountService.GetCurrent() (TIER0-CHUNK10-SPEC.md staff-facing follow-up,
    /// 2026-09-25).</summary>
    [Required]
    public string TenantSlug { get; set; } = string.Empty;
    /// <summary>Role ids only, kept for compatibility. Prefer <see cref="Roles"/> when the UI needs names.</summary>
    public List<Guid> RoleList { get; set; } = [];
    /// <summary>The caller's roles resolved against the tenant's Role table (id + display name).
    /// For display/UX only: roles are per-tenant and renameable, so authorization must always use
    /// <see cref="Permissions"/>, never a role name. Ids in RoleList with no matching Role row are omitted.</summary>
    public List<CurrentUserRoleModel> Roles { get; set; } = [];
    public List<PermissionConstants> Permissions { get; set; } = [];
    /// <summary>Chunk 55a: where this user lands after signing in (default Desk). Set through `PUT /users/me`.</summary>
    [Required]
    public StaffLandingPageConstants LandingPage { get; set; }
}

/// <summary>A role the current user holds, as reported by <c>GET /users/me</c> (id + display name only).</summary>
public class CurrentUserRoleModel : AbstractValidatableModel, IModel
{
    [Required]
    public Guid RoleId { get; set; }
    [Required]
    public string Name { get; set; } = string.Empty;
}
