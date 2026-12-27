namespace Nullref.HireHub.Services.Models;

/// <summary>
/// Thrown when the request is well-formed but a business rule refuses it and the rule has a stable
/// machine-readable name (<c>compensation_required_for_posting</c>, <c>openings_required</c>, INTEGRATION-API-SPEC.md
/// 6.7). The Hosting library's <c>ServiceExceptionHandler</c> maps it to HTTP 422 with <see cref="Code"/> in the
/// ProblemDetails <c>code</c> extension. Plain field-level validation failures keep using Nullref.Common's
/// <c>RequestValidationException</c> (422 <c>validation_failed</c> with field errors).
/// </summary>
public class CodedUnprocessableException(string code, string message) : Exception(message)
{
    /// <summary>Stable snake_case identifier, e.g. "openings_required".</summary>
    public string Code { get; } = code;
}
