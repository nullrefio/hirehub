using static Nullref.Common.ModelBases.CommonExtensions;

namespace Nullref.HireHub.Hosting.Middleware;

/// <summary>Copies the TenantId claim UserFederationMiddleware stamped onto the scoped
/// IUserContextService.TenantId — the same separation of concerns as UserContextMiddleware
/// (CONVENTIONS.md §7). Must run after UseAuthentication() + UseUserFederation().</summary>
public sealed class TenantIdContextMiddleware
{
    private readonly RequestDelegate _next;

    public TenantIdContextMiddleware(RequestDelegate next)
    {
        _next = next.ThrowIfArgumentNull();
    }

    public async Task Invoke(HttpContext context, IUserContextService userContext)
    {
        var claim = context.User?.FindFirst(UserFederationMiddleware.TenantIdClaimType)?.Value;
        if (Guid.TryParse(claim, out var tenantId))
            userContext.TenantId = tenantId;

        await _next(context);
    }
}

public static class TenantIdContextMiddlewareExtensions
{
    public static IApplicationBuilder UseTenantIdContext(this IApplicationBuilder app)
        => app.UseMiddleware<TenantIdContextMiddleware>();
}
