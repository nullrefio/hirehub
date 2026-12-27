using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace Nullref.HireHub.Hosting.Exceptions;

/// <summary>
/// The one place an RFC 7807 ProblemDetails body with a stable machine-readable <c>code</c> extension is
/// written (INTEGRATION-API-SPEC.md 6.7), built by MVC's ProblemDetailsFactory so every such body has the same
/// shape (type, title, status, detail, traceId, code). Used by <see cref="ServiceExceptionHandler"/> for the
/// 409 and 403 exceptions and directly by middleware that answers without throwing (the IntegrationApi's
/// client middleware runs on every request of a blocked client and must not log an unhandled exception each time).
/// </summary>
public static class CodedProblemResponse
{
    public static async Task WriteAsync(
        ProblemDetailsFactory factory,
        HttpContext httpContext,
        int statusCode,
        string code,
        string detail,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, object?>? extensions = null)
    {
        var problem = factory.CreateProblemDetails(httpContext, statusCode: statusCode, detail: detail);
        // MVC's factory only knows a title for the statuses it maps (400, 404, 409, 413, 422 ...); 429 for example gets none.
        problem.Title ??= Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(statusCode);
        problem.Extensions["code"] = code;
        if (extensions != null)
        {
            foreach (var (key, value) in extensions)
                problem.Extensions[key] = value;
        }

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
    }
}
