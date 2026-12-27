namespace Nullref.HireHub.Services.Models;

/// <summary>
/// Thrown when a record does not exist FOR THIS CALLER and the reason has a stable machine-readable name
/// (<c>job_not_found</c>, INTEGRATION-API-SPEC.md 6.7). The id may not exist at all or may belong to another
/// integration client; the two cases must look identical, so both throw this. The Hosting library's
/// <c>ServiceExceptionHandler</c> maps it to HTTP 404 with <see cref="Code"/> in the ProblemDetails <c>code</c>
/// extension. Kept apart from Nullref.Common's <c>EntityNotFoundException</c> (404 without a code) so the staff
/// side is unchanged.
/// </summary>
public class CodedNotFoundException(string code, string message) : Exception(message)
{
    /// <summary>Stable snake_case identifier, e.g. "job_not_found".</summary>
    public string Code { get; } = code;
}
