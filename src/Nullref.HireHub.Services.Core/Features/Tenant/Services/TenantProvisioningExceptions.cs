namespace Nullref.HireHub.Services.Core.Features.Tenant.Services;

/// <summary>Thrown by <see cref="ITenantProvisioningService"/> when the request itself is
/// malformed (bad email format, weak password, missing/too-long names) — TenantController maps
/// this to a 400.</summary>
public class TenantValidationException(string message) : Exception(message);

/// <summary>Thrown when a Tenant with the same name, or an admin account with the same email,
/// already exists — makes tenant creation idempotent-safe against retries/double submits
/// instead of silently creating a duplicate tenant. TenantController maps this to a 409.</summary>
public class DuplicateTenantException(string message) : Exception(message);
