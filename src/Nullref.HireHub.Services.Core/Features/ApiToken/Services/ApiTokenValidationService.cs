using Microsoft.Extensions.Logging;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.Services.Core.Features.ApiToken.Services;

public interface IApiTokenValidationService
{
    /// <summary>The identity behind a presented API token, or null when it is missing, malformed,
    /// unknown, deleted or expired. Never throws for bad input.</summary>
    Task<ApiTokenIdentity?> Validate(string? presentedToken);
}

/// <summary>
/// Resolves a presented bearer token to a tenant. Called by the ApiToken authentication handler,
/// i.e. BEFORE the request's tenant is known, so it derives from AdminServiceBase (Admin DB only)
/// and must never depend on IServiceConfiguration, which would open the tenant DbContext against
/// an unset TenantId. Deliberately carries no CQRS attributes: it is not a mediator operation.
///
/// Flow: cheap length/emptiness rejection (no hashing, no DB) -> SHA-256 -> cache -> on a miss one
/// indexed Admin-DB lookup by hash that also enforces the expiry, then cache the positive result.
/// Nothing that identifies a token (plaintext or hash) is ever logged.
/// </summary>
[ScopedLifetime]
public class ApiTokenValidationService(ILoggerFactory loggerFactory, AdminDataContextType adminContext, IApiTokenCache cache)
    : AdminServiceBase(loggerFactory, adminContext), IApiTokenValidationService
{
    /// <summary>Real tokens are ~47 chars ("hh_" + 43); anything longer than this is garbage and is
    /// rejected before any hashing or database work.</summary>
    public const int MaxTokenLength = 256;

    public async Task<ApiTokenIdentity?> Validate(string? presentedToken)
    {
        if (string.IsNullOrWhiteSpace(presentedToken) || presentedToken.Length > MaxTokenLength)
            return null;

        var hash = ApiTokenHasher.Hash(presentedToken);
        if (cache.TryGet(hash, out var cached))
            return cached;

        var now = DateTime.UtcNow;
        var entity = await AdminContext.ApiToken
            .FirstOrDefaultAsync(x => x.TokenHash == hash && (x.ExpiresAt == null || x.ExpiresAt > now));
        if (entity == null)
            return null;

        var identity = new ApiTokenIdentity(entity.Id, entity.TenantId, entity.Name,
            entity.ExpiresAt.HasValue ? DateTime.SpecifyKind(entity.ExpiresAt.Value, DateTimeKind.Utc) : null,
            entity.IntegrationClientId);
        cache.Set(hash, identity);

        // Telemetry only: a failure here must never turn a valid token into a rejected request.
        // Reaching this line means a cache miss, so it happens at most once per cache TTL.
        try
        {
            entity.LastUsedAt = now;
            await AdminContext.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not record LastUsedAt for API token {ApiTokenId}", entity.Id);
        }

        return identity;
    }
}
