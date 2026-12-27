using Nullref.HireHub.Services.Core.Features.DemoSite.Services;
using static Nullref.Common.ModelBases.CommonExtensions;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;

namespace Nullref.HireHub.RestApi.Middleware;

/// <summary>
/// Resolves IUserContextService.TenantId for the anonymous public career-site routes
/// (TIER0-CHUNK6-SPEC.md §0 Decision 3) — deliberately NOT reusing
/// UserFederationMiddleware/TenantIdContextMiddleware, which exist specifically to turn a
/// validated JWT claim into TenantId. A career-site visitor carries no JWT at all, so this
/// middleware reads the "tenantSlug" route value instead, looks it up against
/// AdminDataContext.Tenant, and sets IUserContextService.TenantId directly — the exact same end
/// state the JWT path produces, reached a different way, which is what lets
/// PublicCareerSiteService (and every service it calls into) rely on ServiceBase's ordinary
/// ambient TenantContext with no special-casing.
///
/// This repo's routing is MVC-controller-based throughout (no minimal-API route groups anywhere
/// else), so this is registered globally in Program.cs like every other middleware here and
/// scopes itself with a path-prefix check, rather than attaching to a route group.
///
/// Must run before UseUserContext()/UseAuthorization() (TenantId has to be set before any
/// scoped service that resolves TenantDataContextType is first touched) and has nothing to do
/// with UseAuthentication()/UseUserFederation() — those two are no-ops on an unauthenticated
/// request regardless of ordering.
/// </summary>
public sealed class PublicTenantResolutionMiddleware
{
    public const string RoutePrefix = "/api/v1/public";

    private readonly RequestDelegate _next;

    public PublicTenantResolutionMiddleware(RequestDelegate next)
    {
        _next = next.ThrowIfArgumentNull();
    }

    public async Task Invoke(HttpContext context, AdminDataContextType adminContext, IUserContextService userContext, ILogger<PublicTenantResolutionMiddleware> logger)
    {
        if (!context.Request.Path.StartsWithSegments(RoutePrefix, out var remaining))
        {
            await _next(context);
            return;
        }

        // "/api/v1/public/{tenantSlug}/..." -> the first non-empty remaining segment.
        var slug = remaining.Value?.Trim('/').Split('/', 2).FirstOrDefault();
        if (string.IsNullOrWhiteSpace(slug))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        // "/api/v1/public/demo/..." is the tenant-less DEMO SITE controller (PublicDemoController); "demo" is a
        // reserved slug (TenantProvisioningService never issues it), so no tenant is resolved for it.
        if (string.Equals(slug, DemoSignInService.ReservedSlug, StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        var tenant = await adminContext.Tenant.AsNoTracking()
            .Where(x => x.Slug == slug && x.IsCreated)
            .Select(x => new { x.Id })
            .FirstOrDefaultAsync();

        if (tenant == null)
        {
            logger.LogInformation("Public career-site request for unknown or not-yet-created tenant slug {Slug}.", slug);
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        userContext.TenantId = tenant.Id;

        await _next(context);
    }
}

public static class PublicTenantResolutionMiddlewareExtensions
{
    public static IApplicationBuilder UsePublicTenantResolution(this IApplicationBuilder app)
        => app.UseMiddleware<PublicTenantResolutionMiddleware>();
}
