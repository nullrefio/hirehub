using System.Security.Claims;
using Microsoft.Extensions.Caching.Memory;
using static Nullref.Common.ModelBases.CommonExtensions;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Hosting.Middleware;

/// <summary>
/// Resolves the current tenant from the caller's identity for
/// HireHub's local-JWT auth (CONVENTIONS.md §5) instead of Azure AD federation: there is no
/// `aud`/tenant-application-id check to make (HireHub issues its own tokens, it doesn't
/// validate someone else's), so this middleware is just the "resolve tenant from identity"
/// half of the pipeline. Flow: (1) read the Email claim off the validated token, (2)
/// look up UserMapping by Email in the Admin DB to find TenantId, (3) open that tenant's
/// TenantDataContext and confirm an active UserAccount row exists, (4) stamp a TenantId claim
/// onto the ClaimsIdentity. TenantIdContextMiddleware (this folder) then copies that claim onto
/// the scoped IUserContextService.TenantId — a two-middleware separation
/// so a second middleware, not this one, is what services actually read from. The per-user
/// lookup is cached 1 minute (IMemoryCache) since it runs on every request.
///
/// Must run AFTER UseAuthentication() and BEFORE UseUserContext()/TenantIdContextMiddleware.
/// </summary>
public sealed class UserFederationMiddleware
{
    public const string TenantIdClaimType = "hirehub_tenant_id";

    /// <summary>The RestApi's list: its anonymous sign-in routes plus swagger and the favicon.</summary>
    public static readonly string[] DefaultAnonymousPathSegments = ["/api/v1/auth", "/swagger", "/favicon.ico"];

    private readonly RequestDelegate _next;
    private readonly string[] _anonymousPathSegments;

    public UserFederationMiddleware(RequestDelegate next, UserFederationOptions options)
    {
        _next = next.ThrowIfArgumentNull();
        _anonymousPathSegments = options.ThrowIfArgumentNull().AnonymousPathSegments;
    }

    public async Task Invoke(
        HttpContext context,
        AdminDataContextType adminContext,
        // The per-tenant-id factory DataContextInstaller registers, NOT a pre-resolved
        // DbContextOptions<TenantDataContextType>: this middleware only learns the tenant id from
        // UserMapping below, so options bound to the request's ambient tenant can't be right
        // (and no such registration exists - every request used to 500 on a real backend; found
        // 2026-09-26 while running the API against the MockData-seeded database).
        Func<Guid, Microsoft.EntityFrameworkCore.DbContextOptions<TenantDataContextType>> tenantOptionsFactory,
        IMemoryCache cache,
        ILogger<UserFederationMiddleware> logger)
    {
        if (context.User?.Identity?.IsAuthenticated == true && !IsAnonymousPath(context))
        {
            await EnsureUserFederated(context, adminContext, tenantOptionsFactory, cache, logger);
        }

        await _next(context);
    }

    private bool IsAnonymousPath(HttpContext context)
        => _anonymousPathSegments.Any(x => context.Request.Path.StartsWithSegments(x));

    private async Task EnsureUserFederated(HttpContext context, AdminDataContextType adminContext, Func<Guid, Microsoft.EntityFrameworkCore.DbContextOptions<TenantDataContextType>> tenantOptionsFactory, IMemoryCache cache, ILogger logger)
    {
        var email = context.User!.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrWhiteSpace(email))
        {
            logger.LogWarning("Authenticated request has no Email claim; cannot federate to a tenant.");
            return;
        }

        var tenantId = await cache.GetOrCreateAsync($"{nameof(UserFederationMiddleware)}|{email}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);

            var mapping = await adminContext.UserMapping.AsNoTracking().FirstOrDefaultAsync(x => x.Email == email);
            if (mapping == null)
            {
                logger.LogError("No UserMapping found for {Email}.", email);
                return (Guid?)null;
            }

            await using var tenantContext = TenantDataContextType.Create(tenantOptionsFactory(mapping.TenantId), mapping.TenantId);
            var activeUser = await tenantContext.UserAccount.AsNoTracking()
                .FirstOrDefaultAsync(x => x.UserId == mapping.UserId && x.IsActive);
            if (activeUser == null)
            {
                logger.LogError("UserMapping found for {Email} but no active UserAccount in tenant {TenantId}.", email, mapping.TenantId);
                return (Guid?)null;
            }

            return mapping.TenantId;
        });

        if (tenantId is not { } resolvedTenantId)
            return;

        if (context.User.Identity is ClaimsIdentity identity)
        {
            identity.AddClaim(new Claim(TenantIdClaimType, resolvedTenantId.ToString()));
        }
    }
}

/// <summary>Options of <see cref="UserFederationMiddleware"/>: the path prefixes on which an authenticated caller is NOT federated to a tenant.</summary>
public sealed record UserFederationOptions(string[] AnonymousPathSegments);

public static class UserFederationMiddlewareExtensions
{
    /// <param name="anonymousPathSegments">Path prefixes to skip; omit for the RestApi default ("/api/v1/auth", "/swagger", "/favicon.ico").
    /// The MobileApi passes only swagger and the favicon, because its logout endpoint lives under "/api/v1/auth" and needs the tenant.</param>
    public static IApplicationBuilder UseUserFederation(this IApplicationBuilder app, params string[] anonymousPathSegments)
        => app.UseMiddleware<UserFederationMiddleware>(new UserFederationOptions(
            anonymousPathSegments.Length == 0 ? UserFederationMiddleware.DefaultAnonymousPathSegments : anonymousPathSegments));
}
