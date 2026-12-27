using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;
using Nullref.HireHub.Hosting.Exceptions;
using Nullref.HireHub.IntegrationApi.Limits;

namespace Nullref.HireHub.IntegrationApi.Middleware;

/// <summary>
/// Puts <see cref="FailedAuthenticationLimiter"/> in front of authentication (INTEGRATION-API-SPEC.md section 7, Chunk 46f). For paths under
/// <c>/api</c>: an address that has already caused too many failures in the window gets 429 <c>too_many_failed_authentications</c>
/// with <c>Retry-After</c> and NO token lookup; otherwise the request runs, and if it ends as a 401 (no token, malformed, unknown,
/// expired or revoked) the failure is counted. Anything else (403, 404, 429 from the per-client limiter, success) is not a failed
/// authentication. <c>/health</c> and Swagger are outside the prefix. Must run after <c>UseForwardedHeaders</c> so the address is the caller's.
/// </summary>
public sealed class FailedAuthenticationLimiterMiddleware(RequestDelegate next, FailedAuthenticationLimiter limiter, IOptions<IntegrationLimitsOptions> options)
{
    public const string ErrorCode = "too_many_failed_authentications";
    private static readonly PathString ApiPrefix = new("/api");
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public async Task Invoke(HttpContext context, ProblemDetailsFactory problemDetailsFactory)
    {
        if (!context.Request.Path.StartsWithSegments(ApiPrefix))
        {
            await next(context);
            return;
        }

        var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var limit = options.Value.FailedAuthenticationsPerMinute;

        if (limiter.IsBlocked(address, limit, Window, out var retryAfter))
        {
            context.Response.Headers.RetryAfter = RetryAfterSeconds(retryAfter);
            await CodedProblemResponse.WriteAsync(problemDetailsFactory, context, StatusCodes.Status429TooManyRequests, ErrorCode,
                "Too many failed authentications from this address. Try again later.", context.RequestAborted);
            return;
        }

        await next(context);

        if (context.Response.StatusCode == StatusCodes.Status401Unauthorized)
            limiter.RecordFailure(address, Window);
    }

    /// <summary>Whole seconds, rounded up, at least 1.</summary>
    internal static string RetryAfterSeconds(TimeSpan value)
        => Math.Max(1, (int)Math.Ceiling(value.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
}
