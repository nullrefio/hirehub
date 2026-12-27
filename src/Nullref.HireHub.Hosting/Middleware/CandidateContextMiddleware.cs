using Microsoft.AspNetCore.Authentication;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Services.Core.Features.Auth.Services;
using static Nullref.Common.ModelBases.CommonExtensions;

namespace Nullref.HireHub.Hosting.Middleware;

/// <summary>
/// Authenticates the candidate session for the candidate-only routes (CANDIDATE-HUB-PLAN.md §2.4).
/// For paths under "/api/v1/candidate" it runs AuthenticateAsync("CandidateBearer"); on failure it
/// answers 401 and stops. On success it fills the scoped ICandidateContextService (Email, TenantId,
/// Slug) AND IUserContextService.TenantId (the same end state PublicTenantResolutionMiddleware
/// reaches, so ServiceBase.TenantContext needs no special-casing). It never sets UserId, so
/// IUserContextService.HasUserValue stays false and no [HasPermission] filter can treat the
/// caller as staff.
///
/// Placement: right after UseAuthentication() and BEFORE UseUserFederation(). HttpContext.User is
/// deliberately left untouched (still whatever the default staff scheme produced, i.e. anonymous
/// for a candidate token because its audience does not match), so a candidate principal never
/// reaches UserFederationMiddleware/TenantIdContextMiddleware/UserContextMiddleware, which key
/// off NameIdentifier/Email/hirehub_tenant_id claims a candidate token does not carry. The
/// controllers' [Authorize(AuthenticationSchemes = "CandidateBearer")] authenticates the scheme
/// again on its own inside UseAuthorization(), so nothing depends on HttpContext.User here.
/// UseAuthorization() and UseRateLimiter() stay after this middleware, order unchanged.
/// </summary>
public sealed class CandidateContextMiddleware
{
    public const string RoutePrefix = "/api/v1/candidate";

    private readonly RequestDelegate _next;

    public CandidateContextMiddleware(RequestDelegate next)
    {
        _next = next.ThrowIfArgumentNull();
    }

    public async Task Invoke(HttpContext context, ICandidateContextService candidateContext, IUserContextService userContext)
    {
        if (!context.Request.Path.StartsWithSegments(RoutePrefix))
        {
            await _next(context);
            return;
        }

        var result = await context.AuthenticateAsync(CandidateAuthDefaults.Scheme);
        var principal = result.Principal;
        var email = principal?.FindFirst(CandidateClaimTypes.Email)?.Value;
        var slug = principal?.FindFirst(CandidateClaimTypes.Slug)?.Value;

        if (!result.Succeeded
            || principal!.FindFirst(CandidateClaimTypes.TokenUse)?.Value != CandidateClaimTypes.TokenUseCandidate
            || string.IsNullOrWhiteSpace(email)
            || !Guid.TryParse(principal.FindFirst(CandidateClaimTypes.Tenant)?.Value, out var tenantId)
            || tenantId == Guid.Empty)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        candidateContext.Email = email;
        candidateContext.TenantId = tenantId;
        candidateContext.Slug = slug;
        userContext.TenantId = tenantId;

        await _next(context);
    }
}

/// <summary>
/// The tolerant twin of <see cref="CandidateContextMiddleware"/> for the routes that BOTH sides of the mobile app share (sign out, push registration;
/// MOBILE-APP-PLAN.md section 7.5, "any signed-in party"). For the configured path prefixes it tries the CandidateBearer scheme and, when the request carries a
/// valid candidate session token, fills the same scoped candidate and tenant context; for anything else (a staff token, no token, a bad token) it does
/// NOTHING and lets the request continue, so the staff middlewares and the endpoint's own authorization decide. It never answers 401 itself. Same placement as
/// the strict one: after UseAuthentication, before UseUserFederation.
/// </summary>
public sealed class SharedCandidateContextMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string[] _prefixes;

    public SharedCandidateContextMiddleware(RequestDelegate next, string[] prefixes)
    {
        _next = next.ThrowIfArgumentNull();
        _prefixes = prefixes.ThrowIfArgumentNull();
    }

    public async Task Invoke(HttpContext context, ICandidateContextService candidateContext, IUserContextService userContext)
    {
        if (!_prefixes.Any(x => context.Request.Path.StartsWithSegments(x)))
        {
            await _next(context);
            return;
        }

        // Cheap pre-check: no Bearer header, nothing to validate.
        if (context.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var result = await context.AuthenticateAsync(CandidateAuthDefaults.Scheme);
            var principal = result.Principal;
            var email = principal?.FindFirst(CandidateClaimTypes.Email)?.Value;

            if (result.Succeeded
                && principal!.FindFirst(CandidateClaimTypes.TokenUse)?.Value == CandidateClaimTypes.TokenUseCandidate
                && !string.IsNullOrWhiteSpace(email)
                && Guid.TryParse(principal.FindFirst(CandidateClaimTypes.Tenant)?.Value, out var tenantId)
                && tenantId != Guid.Empty)
            {
                candidateContext.Email = email;
                candidateContext.TenantId = tenantId;
                candidateContext.Slug = principal.FindFirst(CandidateClaimTypes.Slug)?.Value;
                userContext.TenantId = tenantId;
            }
        }

        await _next(context);
    }
}

public static class CandidateContextMiddlewareExtensions
{
    public static IApplicationBuilder UseCandidateContext(this IApplicationBuilder app)
        => app.UseMiddleware<CandidateContextMiddleware>();

    /// <summary>See <see cref="SharedCandidateContextMiddleware"/>; <paramref name="sharedPrefixes"/> are path prefixes such as "/api/v1/devices".</summary>
    public static IApplicationBuilder UseSharedCandidateContext(this IApplicationBuilder app, params string[] sharedPrefixes)
        => app.UseMiddleware<SharedCandidateContextMiddleware>((object)sharedPrefixes);
}
