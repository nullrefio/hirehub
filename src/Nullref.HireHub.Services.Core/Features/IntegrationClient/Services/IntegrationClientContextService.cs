namespace Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

/// <summary>The integration client the current request acts as, filled by the IntegrationApi's
/// IntegrationClientMiddleware from the token's bound, active client. Integration services read the caller
/// from here and never from the request body (the same rule as UserContextService.UserId). Left EMPTY
/// (HasClient false) for a token bound to no client, which is only allowed on <c>GET /ping</c>.</summary>
public interface IIntegrationClientContextService
{
    Guid? ClientId { get; set; }
    string? Name { get; set; }
    string? Slug { get; set; }
    string? SourceLabel { get; set; }
    Guid? DefaultPipelineId { get; set; }
    Guid? DefaultRecruiterUserId { get; set; }
    /// <summary>Whether the client may read /postings (opt-in per client, Chunk 46c). Filled with the rest.</summary>
    bool CanReadPostings { get; set; }
    /// <summary>M20: the client opted in to <c>/users</c>. The user service reads the client row itself (a role mapping must apply at once, not after the one-minute cache), so this mirrors the flag for tests and diagnostics.</summary>
    bool CanManageUsers { get; set; }
    /// <summary>The API token the request presented (also on IApiTokenContextService).</summary>
    Guid? TokenId { get; set; }
    bool HasClient { get; }
}

[ScopedLifetime]
public class IntegrationClientContextService : IIntegrationClientContextService
{
    public Guid? ClientId { get; set; }
    public string? Name { get; set; }
    public string? Slug { get; set; }
    public string? SourceLabel { get; set; }
    public Guid? DefaultPipelineId { get; set; }
    public Guid? DefaultRecruiterUserId { get; set; }
    public bool CanReadPostings { get; set; }
    public bool CanManageUsers { get; set; }
    public Guid? TokenId { get; set; }
    public bool HasClient => ClientId.HasValue && ClientId.Value != Guid.Empty;
}
