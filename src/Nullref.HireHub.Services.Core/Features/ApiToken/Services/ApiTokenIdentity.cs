namespace Nullref.HireHub.Services.Core.Features.ApiToken.Services;

/// <summary>What a validated API token proves: which token, which tenant it acts for, which integration
/// client it is bound to (null for a legacy unbound token) and when it stops working (null = never).
/// Carries no secret - neither the token nor its hash.</summary>
public sealed record ApiTokenIdentity(Guid TokenId, Guid TenantId, string Name, DateTime? ExpiresAt, Guid? IntegrationClientId);
