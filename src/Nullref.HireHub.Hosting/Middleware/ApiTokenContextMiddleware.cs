using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Nullref.HireHub.Hosting.Authentication;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;
using static Nullref.Common.ModelBases.CommonExtensions;

namespace Nullref.HireHub.Hosting.Middleware;

/// <summary>Options of <see cref="ApiTokenContextMiddleware"/>: the path prefix it guards.</summary>
public sealed record ApiTokenContextOptions(PathString PathPrefix);

/// <summary>
/// Authenticates machine-to-machine API tokens for the routes under a path prefix (the
/// IntegrationApi host passes "/api"; RestApi no longer uses it). For those paths it runs
/// AuthenticateAsync("ApiToken"); on failure it answers 401 with no body and stops. On success it
/// fills the scoped IApiTokenContextService AND IUserContextService.TenantId (so
/// ServiceBase.TenantContext resolves the right tenant schema with no special-casing). It never
/// sets UserId, so HasUserValue stays false and no staff permission check can treat the caller as
/// staff. Paths outside the prefix (/health, /swagger) pass through untouched.
///
/// Moved from RestApi in Chunk 46a (it was fixed to "/api/v1/machine" there). Modelled on the
/// former CandidateContextMiddleware shape. Because ApiToken is the default scheme of the host
/// that uses it, UseAuthentication has already put the token principal on HttpContext.User by the
/// time this runs; the second AuthenticateAsync here is answered from the token cache, not the
/// database.
/// </summary>
public sealed class ApiTokenContextMiddleware
{
    private readonly RequestDelegate _next;
    private readonly PathString _pathPrefix;

    public ApiTokenContextMiddleware(RequestDelegate next, ApiTokenContextOptions options)
    {
        _next = next.ThrowIfArgumentNull();
        _pathPrefix = options.ThrowIfArgumentNull().PathPrefix;
    }

    public async Task Invoke(HttpContext context, IApiTokenContextService apiTokenContext, IUserContextService userContext)
    {
        if (!context.Request.Path.StartsWithSegments(_pathPrefix))
        {
            await _next(context);
            return;
        }

        var result = await context.AuthenticateAsync(ApiTokenAuthDefaults.Scheme);
        var principal = result.Principal;

        if (!result.Succeeded
            || principal!.FindFirst(ApiTokenClaimTypes.TokenUse)?.Value != ApiTokenClaimTypes.TokenUseApi
            || !Guid.TryParse(principal.FindFirst(ApiTokenClaimTypes.TokenId)?.Value, out var tokenId)
            || tokenId == Guid.Empty
            || !Guid.TryParse(principal.FindFirst(ApiTokenClaimTypes.Tenant)?.Value, out var tenantId)
            || tenantId == Guid.Empty)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        apiTokenContext.TokenId = tokenId;
        apiTokenContext.TenantId = tenantId;
        apiTokenContext.Name = principal.FindFirst(ApiTokenClaimTypes.Name)?.Value;
        apiTokenContext.ExpiresAt = result.Properties?.Items.TryGetValue(ApiTokenClaimTypes.ExpiresAtProperty, out var expires) == true
            && DateTime.TryParse(expires, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var expiresAt)
                ? expiresAt
                : null;
        // Absent (or unparsable) = a legacy token bound to no integration client (Chunk 46b).
        apiTokenContext.IntegrationClientId = Guid.TryParse(principal.FindFirst(ApiTokenClaimTypes.IntegrationClient)?.Value, out var clientId) && clientId != Guid.Empty
            ? clientId
            : null;
        userContext.TenantId = tenantId;

        await _next(context);
    }
}

public static class ApiTokenContextMiddlewareExtensions
{
    /// <summary>Guards every path under <paramref name="prefix"/> (e.g. "/api"); place it after
    /// UseAuthentication.</summary>
    public static IApplicationBuilder UseApiTokenContext(this IApplicationBuilder app, string prefix)
    {
        if (string.IsNullOrWhiteSpace(prefix) || !prefix.StartsWith('/'))
            throw new ArgumentException("The prefix must start with '/'.", nameof(prefix));

        return app.UseMiddleware<ApiTokenContextMiddleware>(new ApiTokenContextOptions(new PathString(prefix.TrimEnd('/'))));
    }
}
