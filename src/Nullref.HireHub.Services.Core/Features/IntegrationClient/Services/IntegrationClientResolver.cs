namespace Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

public interface IIntegrationClientResolver
{
    /// <summary>The ACTIVE client with this id in the caller's tenant, or null when it does not exist or is
    /// inactive (the middleware answers 403 for both). Served from <see cref="IIntegrationClientCache"/>
    /// when possible; only an active client is cached.</summary>
    Task<IntegrationClientSnapshot?> ResolveActive(Guid clientId);
}

/// <summary>
/// The tenant-schema lookup behind IntegrationClientMiddleware. A tenant-scoped service like any other
/// (it needs UserContextService.TenantId, which ApiTokenContextMiddleware has already set), kept apart
/// from IntegrationClientService because it is a plain lookup, not a mediator operation: it carries no
/// CQRS attributes.
/// </summary>
[ScopedLifetime]
public class IntegrationClientResolver(IServiceConfiguration serviceConfiguration, IIntegrationClientCache cache)
    : ServiceBase(serviceConfiguration), IIntegrationClientResolver
{
    public async Task<IntegrationClientSnapshot?> ResolveActive(Guid clientId)
    {
        var tenantId = UserContextService.TenantId;
        if (clientId == Guid.Empty)
            return null;

        if (cache.TryGet(tenantId, clientId, out var cached))
            return cached;

        var snapshot = await TenantContext.IntegrationClient.AsNoTracking()
            .Where(x => x.Id == clientId && x.IsActive)
            .Select(x => new IntegrationClientSnapshot(x.Id, x.Name, x.Slug, x.SourceLabel, x.DefaultPipelineId, x.DefaultRecruiterUserId, x.CanReadPostings, x.CanManageUsers))
            .FirstOrDefaultAsync();
        if (snapshot != null)
            cache.Set(tenantId, snapshot);

        return snapshot;
    }
}
