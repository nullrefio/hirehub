namespace Nullref.HireHub.Services.Core.Features.Role.Services;

/// <summary>Thrown when a caller tries to rename/repermission/delete a built-in role
/// (IsEditable=false — Admin/Recruiter/Manager, seeded by TenantSeedDataService).
/// RoleController maps this to a 400.</summary>
public class RoleNotEditableException(string message) : Exception(message);
