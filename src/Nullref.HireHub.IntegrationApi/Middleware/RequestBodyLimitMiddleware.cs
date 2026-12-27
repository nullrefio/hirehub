using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;
using Nullref.HireHub.Hosting.Exceptions;
using Nullref.HireHub.IntegrationApi.Limits;

namespace Nullref.HireHub.IntegrationApi.Middleware;

/// <summary>
/// Request body limits (INTEGRATION-API-SPEC.md section 7, Chunk 46f): 1 MB for JSON (8 MB on the <c>:batch</c> routes), 202 MB (20 resumes of 10 MB plus multipart framing, <see cref="IntegrationLimitsOptions.MaxBatchResumeBodyBytes"/>)
/// for the resume batch <c>POST /candidates:resumes</c>, chosen from the Content-Type and the path. Two layers, so the caller always gets the same 413 body:
/// <list type="number">
/// <item>The limit is set on the server's <see cref="IHttpMaxRequestBodySizeFeature"/> (Kestrel's per-request
/// <c>MaxRequestBodySize</c>), which is what stops a chunked body with no Content-Length and any body that lies about its length.
/// Kestrel then throws while the body is read; <c>ServiceExceptionHandler</c> turns that into the 413 below. Kestrel's default for the
/// whole host is set to the JSON limit in Program.cs as a backstop.</item>
/// <item>A request that DECLARES a Content-Length over the limit is refused here, before anything reads the body, with the
/// 413 <c>payload_too_large</c> ProblemDetails.</item>
/// </list>
/// Runs before authentication on purpose (nothing is read until a controller binds the body, so an oversized unauthenticated
/// request never gets far anyway). Requests without a body are untouched.
/// </summary>
public sealed class RequestBodyLimitMiddleware(RequestDelegate next, IOptions<IntegrationLimitsOptions> options)
{
    private const string MultipartPrefix = "multipart/form-data";

    public async Task Invoke(HttpContext context, ProblemDetailsFactory problemDetailsFactory)
    {
        var limits = options.Value;
        var limit = IsMultipart(context.Request.ContentType) ? (IsResumeBatchRoute(context.Request.Path) ? limits.MaxBatchResumeBodyBytes : limits.MaxMultipartBodyBytes)
            : IsBatchRoute(context.Request.Path) ? limits.MaxBatchJsonBodyBytes
            : limits.MaxJsonBodyBytes;

        var feature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
            feature.MaxRequestBodySize = limit;

        if (context.Request.ContentLength > limit)
        {
            await CodedProblemResponse.WriteAsync(problemDetailsFactory, context, StatusCodes.Status413PayloadTooLarge,
                ServiceExceptionHandler.PayloadTooLargeCode, $"The request body exceeds the {limit / (1024 * 1024)} MB limit.", context.RequestAborted);
            return;
        }

        await next(context);
    }

    // POST /api/v1/jobs:batch, /users:batch, /applications:batch and /candidates:batch carry many items, so they get the batch limit; the Kestrel backstop and every other route keep 1 MB.
    private static bool IsBatchRoute(PathString path)
        => path.HasValue && path.Value!.EndsWith(":batch", StringComparison.OrdinalIgnoreCase);

    // POST /api/v1/candidates:resumes carries up to 20 files, so a multipart body on it gets the (much larger) resume batch limit; any other multipart body keeps one file's worth.
    private static bool IsResumeBatchRoute(PathString path)
        => path.HasValue && path.Value!.EndsWith(":resumes", StringComparison.OrdinalIgnoreCase);

    private static bool IsMultipart(string? contentType)
        => contentType != null && contentType.StartsWith(MultipartPrefix, StringComparison.OrdinalIgnoreCase);
}
