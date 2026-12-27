namespace Nullref.HireHub.Services.Models;

/// <summary>
/// Thrown when the caller is authenticated but must not do this, and the reason has a stable
/// machine-readable name (for example <c>integration_client_inactive</c>, INTEGRATION-API-SPEC.md 6.7). The Hosting
/// library's <c>ServiceExceptionHandler</c> maps it to HTTP 403 with <see cref="Code"/> in the ProblemDetails
/// <c>code</c> extension. Kept apart from Nullref.Common's <c>ForbiddenException</c> (which has no code and maps
/// to a plain 403) so existing staff-side behaviour is unchanged; sits next to <see cref="ConflictException"/>.
/// </summary>
public class CodedForbiddenException(string code, string message) : Exception(message)
{
    /// <summary>Stable snake_case identifier, e.g. "token_not_bound_to_client".</summary>
    public string Code { get; } = code;
}
