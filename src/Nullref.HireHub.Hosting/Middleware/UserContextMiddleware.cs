using System.Security.Claims;
using static Nullref.Common.ModelBases.CommonExtensions;

namespace Nullref.HireHub.Hosting.Middleware;

/// <summary>Copies the validated token's NameIdentifier claim onto the scoped
/// IUserContextService.UserId, plus RequestId/IpAddress (TIER0-CHUNK3-SPEC.md §6 - read by
/// IAuditService, kept out of Services.Core's own dependencies via IUserContextService the same
/// way UserId/TenantId already are). Must run AFTER UseAuthentication() (CONVENTIONS.md §4).
/// RequestId/IpAddress are set unconditionally, regardless of auth state - every request has a
/// trace id and a remote address even when anonymous.</summary>
public sealed class UserContextMiddleware
{
    private readonly RequestDelegate _next;

    public UserContextMiddleware(RequestDelegate next)
    {
        _next = next.ThrowIfArgumentNull();
    }

    public async Task Invoke(HttpContext context, IUserContextService userContext)
    {
        var value = context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(value, out var userId))
            userContext.UserId = userId;

        userContext.IpAddress = context.Connection.RemoteIpAddress?.ToString();

        await _next(context);
    }
}

public static class UserContextMiddlewareExtensions
{
    public static IApplicationBuilder UseUserContext(this IApplicationBuilder app)
        => app.UseMiddleware<UserContextMiddleware>();
}
