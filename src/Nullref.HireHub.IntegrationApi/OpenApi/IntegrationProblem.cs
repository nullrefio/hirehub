namespace Nullref.HireHub.IntegrationApi.OpenApi;

/// <summary>
/// DOCUMENTATION ONLY: the shape of every error body of this API (RFC 7807 problem details plus the stable <c>code</c> member), so the
/// generated OpenAPI document and a board's client generator have a type for it. The real bodies are built by MVC's ProblemDetailsFactory
/// (<c>Nullref.HireHub.Hosting.Exceptions.CodedProblemResponse</c>); nothing constructs this class at runtime. The operation filter swaps the
/// default <c>ProblemDetails</c> schema for it on every error response.
/// </summary>
public class IntegrationProblem
{
    /// <summary>A URI reference for the HTTP status (RFC 9110); not something to match on.</summary>
    [System.ComponentModel.Description("A URI reference for the HTTP status (RFC 9110); not something to match on.")]
    public string? Type { get; set; }
    /// <summary>The standard reason phrase of the status.</summary>
    [System.ComponentModel.Description("The standard reason phrase of the status.")]
    public string? Title { get; set; }
    /// <summary>The HTTP status code.</summary>
    [System.ComponentModel.Description("The HTTP status code.")]
    public int Status { get; set; }
    /// <summary>A human-readable explanation. It may change between releases: match on <see cref="Code"/>, never on this text.</summary>
    [System.ComponentModel.Description("A human-readable explanation. It may change between releases: match on code, never on this text.")]
    public string? Detail { get; set; }
    /// <summary>The request's trace id, for support requests. The <c>X-Correlation-Id</c> response header is the id to quote.</summary>
    [System.ComponentModel.Description("The request's trace id, for support requests. The X-Correlation-Id response header is the id to quote.")]
    public string? TraceId { get; set; }
    /// <summary>The stable, machine-readable reason (for example <c>job_not_found</c>). Present on every error this API produces except a bodiless 401.</summary>
    [System.ComponentModel.Description("The stable, machine-readable reason (for example job_not_found). Present on every error this API produces except a bodiless 401.")]
    public string? Code { get; set; }
    /// <summary>Only on a 422 <c>validation_failed</c>: the field name (camelCase or dotted) to its messages.</summary>
    [System.ComponentModel.Description("Only on a 422 validation_failed: the field name (camelCase or dotted) to its messages.")]
    public Dictionary<string, List<string>>? Errors { get; set; }
    /// <summary>Only on a 409 <c>duplicate_application</c> caused by this client's own application: its HireHub id.</summary>
    [System.ComponentModel.Description("Only on a 409 duplicate_application caused by this client's own application: its HireHub id.")]
    public Guid? ExistingApplicationId { get; set; }
}
