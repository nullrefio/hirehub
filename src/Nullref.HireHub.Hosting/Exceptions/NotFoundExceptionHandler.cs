using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace Nullref.HireHub.Hosting.Exceptions;

/// <summary>
/// Maps "not found" exceptions thrown from services to HTTP 404 instead of an unhandled 500.
/// <c>ThrowIfNotFound()</c> (Nullref.Common.ModelBases) throws <see cref="EntityNotFoundException"/>,
/// and a few services throw <see cref="KeyNotFoundException"/> directly; the Angular app relies on
/// a 404 meaning "not created yet" (job kickoff, scorecard, interview kit). Every other exception
/// is left unhandled so it still surfaces as a 500.
///
/// The body is built by MVC's <see cref="ProblemDetailsFactory"/> -- the same component a
/// controller's own `return NotFound()` goes through -- so both 404 paths in this API emit the
/// identical RFC 9457 document (`type`, `title`, `status`, `traceId`) under the identical
/// `application/json` content type. It is written with WriteAsJsonAsync rather than
/// IProblemDetailsService on purpose: that service writes `application/problem+json`, which would
/// make exception-driven 404s disagree with NotFound()-driven ones. Hand-rolling the ProblemDetails
/// here previously dropped `type`/`traceId` and titled it "Not found" instead of "Not Found".
/// </summary>
public class NotFoundExceptionHandler(ProblemDetailsFactory problemDetailsFactory) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not (EntityNotFoundException or KeyNotFoundException))
            return false;

        var problemDetails = problemDetailsFactory.CreateProblemDetails(
            httpContext,
            statusCode: StatusCodes.Status404NotFound,
            detail: exception.Message);

        httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
        return true;
    }
}
