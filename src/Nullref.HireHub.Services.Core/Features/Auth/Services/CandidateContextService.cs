namespace Nullref.HireHub.Services.Core.Features.Auth.Services;

/// <summary>The authenticated candidate of the current request (tenant + normalized email), filled
/// by CandidateContextMiddleware from a validated candidate session token. Services read the
/// candidate's identity from here and never accept an email from the request.</summary>
public interface ICandidateContextService
{
    string? Email { get; set; }
    Guid? TenantId { get; set; }
    string? Slug { get; set; }
    bool HasCandidate { get; }
}

public class CandidateContextService : ICandidateContextService
{
    public string? Email { get; set; }
    public Guid? TenantId { get; set; }
    public string? Slug { get; set; }
    public bool HasCandidate => !string.IsNullOrWhiteSpace(Email) && TenantId.HasValue && TenantId.Value != Guid.Empty;
}
