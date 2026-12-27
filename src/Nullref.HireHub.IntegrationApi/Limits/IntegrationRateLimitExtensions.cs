using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Nullref.HireHub.Hosting.Exceptions;
using Nullref.HireHub.IntegrationApi.Middleware;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

namespace Nullref.HireHub.IntegrationApi.Limits;

/// <summary>
/// The per-client rate limits of INTEGRATION-API-SPEC.md section 7 (Chunk 46f), partitioned by integration client, NOT by address
/// (every request of a board comes from the board's server), plus the limits' options and the failed-authentication limiter's registration.
/// <list type="bullet">
/// <item><see cref="PolicyName"/> ("integration"): a token bucket, 600 requests a minute sustained (one token every 100 ms) with a burst of 100. On
/// <c>IntegrationControllerBase</c>, so every controller has it.</item>
/// <item><see cref="UploadPolicyName"/> ("integration-upload"): a fixed window of 60 a minute, on the resume upload. The action-level
/// attribute replaces the controller-level one, so an upload counts against this policy only.</item>
/// </list>
/// A rejected request is 429 <c>rate_limit_exceeded</c> (ProblemDetails) with <c>Retry-After</c>. <c>/health</c> has no policy and is never limited.
/// The partition is the request's client; for a legacy token bound to no client (which can only call <c>/ping</c>) it is the token, and
/// as a last resort the address. Must run after <c>UseIntegrationClientContext</c> so the client is known.
/// </summary>
public static class IntegrationRateLimitExtensions
{
    public const string PolicyName = "integration";
    public const string UploadPolicyName = "integration-upload";
    public const string ErrorCode = "rate_limit_exceeded";

    public static IServiceCollection AddIntegrationRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<IntegrationLimitsOptions>(configuration.GetSection(IntegrationLimitsOptions.SectionName));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<FailedAuthenticationLimiter>();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(PolicyName, httpContext =>
            {
                var limits = httpContext.RequestServices.GetRequiredService<IOptions<IntegrationLimitsOptions>>().Value;
                var requestsPerMinute = Math.Max(1, limits.RequestsPerMinute);
                return RateLimitPartition.GetTokenBucketLimiter(PartitionKey(httpContext), _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = Math.Max(1, limits.Burst),
                    TokensPerPeriod = 1,
                    ReplenishmentPeriod = TimeSpan.FromMinutes(1d / requestsPerMinute),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                });
            });

            options.AddPolicy(UploadPolicyName, httpContext =>
            {
                var limits = httpContext.RequestServices.GetRequiredService<IOptions<IntegrationLimitsOptions>>().Value;
                return RateLimitPartition.GetFixedWindowLimiter(PartitionKey(httpContext), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = Math.Max(1, limits.UploadsPerMinute),
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                });
            });

            options.OnRejected = async (context, cancellationToken) =>
            {
                var httpContext = context.HttpContext;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    httpContext.Response.Headers.RetryAfter = FailedAuthenticationLimiterMiddleware.RetryAfterSeconds(retryAfter);

                var factory = httpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
                await CodedProblemResponse.WriteAsync(factory, httpContext, StatusCodes.Status429TooManyRequests, ErrorCode,
                    "Too many requests. Wait for the number of seconds in the Retry-After header, then retry.", cancellationToken);
            };
        });

        return services;
    }

    private static string PartitionKey(HttpContext httpContext)
    {
        var client = httpContext.RequestServices.GetService<IIntegrationClientContextService>();
        if (client is { HasClient: true })
            return "client:" + client.ClientId;

        var token = httpContext.RequestServices.GetService<IApiTokenContextService>();
        if (token is { HasToken: true })
            return "token:" + token.TokenId;

        return "address:" + (httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
    }
}
