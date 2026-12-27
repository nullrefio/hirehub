namespace Nullref.HireHub.Services.Core.Features.ApiToken.Services;

/// <summary>The authenticated API token of the current request, filled by ApiTokenContextMiddleware
/// from a validated token. Machine-API services read the acting tenant from here and never accept
/// one from the request. Kept apart from IUserContextService.UserId on purpose: an API token is
/// not a user, so HasUserValue stays false for its requests.</summary>
public interface IApiTokenContextService
{
    Guid? TokenId { get; set; }
    Guid? TenantId { get; set; }
    string? Name { get; set; }
    DateTime? ExpiresAt { get; set; }
    /// <summary>The integration client the token is bound to; null for a legacy unbound token (Chunk 46b).
    /// IntegrationClientMiddleware resolves it into IIntegrationClientContextService.</summary>
    Guid? IntegrationClientId { get; set; }
    bool HasToken { get; }
}

public class ApiTokenContextService : IApiTokenContextService
{
    public Guid? TokenId { get; set; }
    public Guid? TenantId { get; set; }
    public string? Name { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public Guid? IntegrationClientId { get; set; }
    public bool HasToken => TokenId.HasValue && TokenId.Value != Guid.Empty && TenantId.HasValue && TenantId.Value != Guid.Empty;
}
