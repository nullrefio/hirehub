using Microsoft.AspNetCore.Mvc.Infrastructure;
using Nullref.HireHub.Hosting.Exceptions;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

namespace Nullref.HireHub.IntegrationApi.Middleware;

/// <summary>
/// Resolves the integration client behind the request's API token (INTEGRATION-API-SPEC.md sections 3-4). Runs
/// right after ApiTokenContextMiddleware, which has already answered 401 for a bad token and filled
/// IApiTokenContextService and the tenant. For paths under <c>/api</c>:
/// <list type="bullet">
/// <item>the token's client is missing from the tenant schema, or inactive: 403 <c>integration_client_inactive</c>
/// on EVERY path including <c>GET /api/v1/ping</c> (the kill switch);</item>
/// <item>a token bound to no client (a legacy Chunk 45 token): 403 <c>token_not_bound_to_client</c>, except on
/// <c>GET /api/v1/ping</c>, which passes with IIntegrationClientContextService left empty so a board can test
/// its connection before the token is bound;</item>
/// <item>otherwise the scoped IIntegrationClientContextService is filled (client id, name, slug, source label,
/// defaults, token id) and every Integration service reads the caller from there, never from the body.</item>
/// </list>
/// Paths outside <c>/api</c> (/health, /swagger) are untouched. The 403 body is the ProblemDetails
/// with a <c>code</c> extension that ServiceExceptionHandler produces for the other coded errors (shared
/// <see cref="CodedProblemResponse"/>); the middleware writes it directly rather than throwing, because a
/// blocked client hits this on every request. The client lookup is a 1-minute cached tenant-schema read
/// (<see cref="IIntegrationClientCache"/>, evicted by IntegrationClientService), so deactivation is instant in the
/// process that made it and lags at most one minute on the others.
/// </summary>
public sealed class IntegrationClientMiddleware
{
    public const string TokenNotBoundToClientCode = "token_not_bound_to_client";
    public const string ClientInactiveCode = "integration_client_inactive";

    private static readonly PathString ApiPrefix = new("/api");
    private static readonly PathString PingPath = new("/api/v1/ping");

    private readonly RequestDelegate _next;

    public IntegrationClientMiddleware(RequestDelegate next)
    {
        _next = next ?? throw new ArgumentNullException(nameof(next));
    }

    /// <summary>Deliberately takes only cheap, dependency-free services as parameters: the client resolver needs the
    /// tenant DbContext, which must not be constructed for paths that never had a tenant set (/health).</summary>
    public async Task Invoke(HttpContext context, IApiTokenContextService apiTokenContext, IIntegrationClientContextService clientContext)
    {
        if (!context.Request.Path.StartsWithSegments(ApiPrefix))
        {
            await _next(context);
            return;
        }

        if (!apiTokenContext.HasToken)
        {
            // ApiTokenContextMiddleware answers 401 before this; defensive only.
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var isPing = HttpMethods.IsGet(context.Request.Method) && IsPingPath(context.Request.Path);

        if (apiTokenContext.IntegrationClientId is not { } clientId)
        {
            if (isPing)
            {
                await _next(context);
                return;
            }

            await Reject(context, TokenNotBoundToClientCode, "This API token is not bound to an integration client. Create a new token for a client in the Integrations admin page.");
            return;
        }

        var client = await context.RequestServices.GetRequiredService<IIntegrationClientResolver>().ResolveActive(clientId);
        if (client == null)
        {
            await Reject(context, ClientInactiveCode, "The integration client of this API token is inactive or no longer exists.");
            return;
        }

        clientContext.ClientId = client.Id;
        clientContext.Name = client.Name;
        clientContext.Slug = client.Slug;
        clientContext.SourceLabel = client.SourceLabel;
        clientContext.DefaultPipelineId = client.DefaultPipelineId;
        clientContext.DefaultRecruiterUserId = client.DefaultRecruiterUserId;
        clientContext.CanReadPostings = client.CanReadPostings;
        clientContext.CanManageUsers = client.CanManageUsers;
        clientContext.TokenId = apiTokenContext.TokenId;

        await _next(context);
    }

    private static bool IsPingPath(PathString path)
        => path.Equals(PingPath, StringComparison.OrdinalIgnoreCase)
           || path.Equals(new PathString(PingPath + "/"), StringComparison.OrdinalIgnoreCase);

    private static Task Reject(HttpContext context, string code, string detail)
        => CodedProblemResponse.WriteAsync(
            context.RequestServices.GetRequiredService<ProblemDetailsFactory>(),
            context,
            StatusCodes.Status403Forbidden,
            code,
            detail,
            context.RequestAborted);
}

public static class IntegrationClientMiddlewareExtensions
{
    /// <summary>Place right after UseApiTokenContext (it needs the token context and the tenant).</summary>
    public static IApplicationBuilder UseIntegrationClientContext(this IApplicationBuilder app)
        => app.UseMiddleware<IntegrationClientMiddleware>();
}
