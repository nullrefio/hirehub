using System.Text.RegularExpressions;
using Serilog.Context;

namespace Nullref.HireHub.IntegrationApi.Middleware;

/// <summary>
/// <c>X-Correlation-Id</c> (INTEGRATION-API-SPEC.md section 7, Chunk 46f): read from the request when it is a sane value, else generated;
/// echoed on EVERY response (also 401, 429 and the exception handler's bodies, because it is set in OnStarting) and pushed into
/// Serilog's LogContext so every log line of the request, including the request-completion line, carries
/// <c>CorrelationId</c>. It is the outermost middleware. A caller-supplied value is only trusted when it is 1 to 100 characters
/// from <c>[A-Za-z0-9._:-]</c> (the same alphabet as an external id): anything else could inject a header or a log line, so it is
/// replaced by a generated one rather than rejected.
/// </summary>
public sealed partial class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-Id";
    public const string LogPropertyName = "CorrelationId";
    public const int MaxLength = 100;

    [GeneratedRegex("^[A-Za-z0-9._:-]{1,100}$", RegexOptions.CultureInvariant)]
    private static partial Regex Allowed();

    public async Task Invoke(HttpContext context)
    {
        var supplied = context.Request.Headers[HeaderName].ToString();
        var correlationId = supplied.Length > 0 && Allowed().IsMatch(supplied) ? supplied : Guid.NewGuid().ToString("N");

        context.Items[HeaderName] = correlationId;
        // Set now AND again when the response starts: the exception handler clears the headers of a response it replaces.
        context.Response.Headers[HeaderName] = correlationId;
        context.Response.OnStarting(static state =>
        {
            var (response, id) = ((HttpResponse, string))state;
            response.Headers[HeaderName] = id;
            return Task.CompletedTask;
        }, (context.Response, correlationId));

        using (LogContext.PushProperty(LogPropertyName, correlationId))
            await next(context);
    }
}
