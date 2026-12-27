using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Hosting.Exceptions;

/// <summary>
/// Maps the "the caller did something not allowed" exceptions services throw to their HTTP
/// statuses instead of an unhandled 500, next to <see cref="NotFoundExceptionHandler"/>:
/// <see cref="ForbiddenException"/> to 403 (e.g. posting into a conversation you are not a
/// participant of) and <see cref="RequestValidationException"/> (thrown by <c>.Validate()</c> and
/// by services for a rule a model cannot express) to 422 with the field errors, the status
/// Hosting's DefaultApiResponses already documents for every action, and
/// <see cref="ConflictException"/> (Chunk 46a) to 409 with its stable <c>code</c> extension, and
/// <see cref="CodedForbiddenException"/> (Chunk 46b) to 403 with its stable <c>code</c> extension, and
/// <see cref="CodedNotFoundException"/> / <see cref="CodedUnprocessableException"/> (Chunk 46c) to 404 / 422 with theirs.
/// A validation 422 carries the code <c>validation_failed</c> too.
/// Any other exception is left unhandled. The bodies are built by MVC's
/// <see cref="ProblemDetailsFactory"/>, like the 404 handler's. Moved here from RestApi so both
/// API hosts share it.
/// </summary>
public class ServiceExceptionHandler(ProblemDetailsFactory problemDetailsFactory) : IExceptionHandler
{
    /// <summary>The <c>code</c> extension of a 422 with field errors (INTEGRATION-API-SPEC.md 6.7).</summary>
    public const string ValidationFailedCode = "validation_failed";

    /// <summary>The <c>code</c> extension of a 413 (Chunk 46f): Kestrel's own request-body limit, an early Content-Length check
    /// and the resume upload's size check all answer with it.</summary>
    public const string PayloadTooLargeCode = "payload_too_large";

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // Kestrel throws BadHttpRequestException (413) when a body being read passes MaxRequestBodySize; MVC model binding
        // may wrap it, so look through the inner exceptions. Without this the caller would get a 500.
        if (IsRequestBodyTooLarge(exception))
        {
            await CodedProblemResponse.WriteAsync(problemDetailsFactory, httpContext, StatusCodes.Status413PayloadTooLarge, PayloadTooLargeCode, "The request body is too large.", cancellationToken);
            return true;
        }

        if (exception is ForbiddenException)
        {
            var forbidden = problemDetailsFactory.CreateProblemDetails(httpContext, statusCode: StatusCodes.Status403Forbidden);
            httpContext.Response.StatusCode = StatusCodes.Status403Forbidden;
            await httpContext.Response.WriteAsJsonAsync(forbidden, cancellationToken);
            return true;
        }

        if (exception is RequestValidationException validation)
        {
            var modelState = new ModelStateDictionary();
            foreach (var (field, errors) in validation.Errors)
                foreach (var error in errors)
                    modelState.AddModelError(field, error.Message);

            var problem = problemDetailsFactory.CreateValidationProblemDetails(httpContext, modelState, statusCode: StatusCodes.Status422UnprocessableEntity);
            problem.Extensions["code"] = ValidationFailedCode;   // Chunk 46c: spec 6.7 gives every 422 a stable code
            httpContext.Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
            return true;
        }

        if (exception is ConflictException conflict)
        {
            await CodedProblemResponse.WriteAsync(problemDetailsFactory, httpContext, StatusCodes.Status409Conflict, conflict.Code, conflict.Message, cancellationToken, conflict.Extensions);
            return true;
        }

        if (exception is CodedNotFoundException codedNotFound)
        {
            await CodedProblemResponse.WriteAsync(problemDetailsFactory, httpContext, StatusCodes.Status404NotFound, codedNotFound.Code, codedNotFound.Message, cancellationToken);
            return true;
        }

        if (exception is CodedUnprocessableException codedUnprocessable)
        {
            await CodedProblemResponse.WriteAsync(problemDetailsFactory, httpContext, StatusCodes.Status422UnprocessableEntity, codedUnprocessable.Code, codedUnprocessable.Message, cancellationToken);
            return true;
        }

        if (exception is CodedForbiddenException codedForbidden)
        {
            await CodedProblemResponse.WriteAsync(problemDetailsFactory, httpContext, StatusCodes.Status403Forbidden, codedForbidden.Code, codedForbidden.Message, cancellationToken);
            return true;
        }

        return false;
    }

    /// <summary>Whether <paramref name="exception"/> is, or wraps, Kestrel's "request body too large" (a <see cref="BadHttpRequestException"/> 413).
    /// MVC's form binding swallows it into a model error that still carries the exception, so the IntegrationApi's model-state
    /// response factory uses this too.</summary>
    public static bool IsRequestBodyTooLarge(Exception? exception)
    {
        for (var depth = 0; exception != null && depth < 8; depth++, exception = exception.InnerException)
        {
            if (exception is BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge })
                return true;
        }

        return false;
    }
}
