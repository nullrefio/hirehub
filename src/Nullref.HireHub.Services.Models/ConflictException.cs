namespace Nullref.HireHub.Services.Models;

/// <summary>
/// Thrown by a service when the request is well-formed but conflicts with the current state
/// (a duplicate application, an id that already belongs to another record). The Hosting library's
/// <c>ServiceExceptionHandler</c> maps it to HTTP 409 with the stable machine-readable
/// <see cref="Code"/> in the ProblemDetails <c>code</c> extension (INTEGRATION-API-SPEC.md 6.7).
/// Lives here rather than in Nullref.Common.ModelBases (which owns ForbiddenException and
/// RequestValidationException) because it is a HireHub-only concept introduced in Chunk 46a.
/// </summary>
public class ConflictException(string code, string message, IReadOnlyDictionary<string, object?>? extensions = null) : Exception(message)
{
    /// <summary>Stable snake_case identifier, e.g. "duplicate_application".</summary>
    public string Code { get; } = code;

    /// <summary>Extra machine-readable members of the ProblemDetails body next to <see cref="Code"/> (Chunk 46e: the 409
    /// <c>duplicate_application</c> carries <c>existingApplicationId</c>). Null when there are none.</summary>
    public IReadOnlyDictionary<string, object?>? Extensions { get; } = extensions;
}
