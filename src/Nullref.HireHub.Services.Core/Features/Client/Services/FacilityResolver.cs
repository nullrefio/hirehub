using Nullref.HireHub.Services.Core.Features.Client.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Client.Services;

public interface IFacilityResolver
{
    /// <summary>
    /// Finds the facility a bare name or an external id means, or creates it (Chunk 57a). See <see cref="FacilityLookup.ResolveOrCreate"/> for the rules. Nothing is saved: the entities are added to
    /// the context for the caller's own <c>SaveChangesAsync</c>. No permission or audit check: internal callers only (CSV import, tests), never a command.
    /// </summary>
    Task<FacilityResolution?> ResolveOrCreate(string? name, string? externalId = null, string? clientHint = null);
}

[ScopedLifetime]
public class FacilityResolver(IServiceConfiguration serviceConfiguration) : ServiceBase(serviceConfiguration), IFacilityResolver
{
    public Task<FacilityResolution?> ResolveOrCreate(string? name, string? externalId = null, string? clientHint = null)
        => FacilityLookup.ResolveOrCreate(TenantContext, name, externalId, clientHint);
}
