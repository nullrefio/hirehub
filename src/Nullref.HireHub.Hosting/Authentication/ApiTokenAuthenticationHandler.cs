using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nullref.HireHub.Services.Core.Features.ApiToken.Services;

namespace Nullref.HireHub.Hosting.Authentication;

/// <summary>
/// Claim types of the API-token principal. Deliberately none of the standard
/// NameIdentifier/Email/hirehub_tenant_id types that the staff middlewares (UserFederation,
/// TenantIdContext, UserContext) read, so a token principal can never be mistaken for a staff user
/// even if it ever ended up in HttpContext.User (it must not: nothing sets it there).
/// </summary>
public static class ApiTokenClaimTypes
{
    public const string TokenId = "hirehub_api_token_id";
    public const string Tenant = "hirehub_api_token_tenant";
    public const string Name = "hirehub_api_token_name";
    /// <summary>The integration client the token is bound to (Chunk 46b). Absent (NOT an empty value) for a
    /// legacy unbound token.</summary>
    public const string IntegrationClient = "hirehub_api_token_client";
    public const string TokenUse = "token_use";
    public const string TokenUseApi = "api";

    /// <summary>AuthenticationProperties item (NOT a claim) carrying the token's expiry as an
    /// ISO-8601 UTC string, absent for a never-expiring token.</summary>
    public const string ExpiresAtProperty = "hirehub_api_token_expires_at";
}

/// <summary>
/// The "ApiToken" authentication scheme: `Authorization: Bearer hh_...` where the value is an
/// opaque, database-backed API token (not a JWT). Validation (hash + cache + Admin-DB lookup) is
/// IApiTokenValidationService's job; this handler only translates the outcome into a principal.
/// Failure carries no detail about WHY (unknown vs expired vs malformed) so the response cannot be
/// used to probe tokens. A staff or candidate JWT presented here is simply an unknown token.
/// Registered as a named, non-default scheme, so a plain [Authorize] never consults it.
/// </summary>
public class ApiTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IApiTokenValidationService validationService)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private const string BearerPrefix = "Bearer ";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(header) || !header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
            return AuthenticateResult.NoResult();

        var identity = await validationService.Validate(header[BearerPrefix.Length..].Trim());
        if (identity == null)
            return AuthenticateResult.Fail("Invalid API token.");

        var claims = new List<Claim>
        {
            new(ApiTokenClaimTypes.TokenId, identity.TokenId.ToString()),
            new(ApiTokenClaimTypes.Tenant, identity.TenantId.ToString()),
            new(ApiTokenClaimTypes.Name, identity.Name),
            new(ApiTokenClaimTypes.TokenUse, ApiTokenClaimTypes.TokenUseApi),
        };
        if (identity.IntegrationClientId.HasValue)
            claims.Add(new Claim(ApiTokenClaimTypes.IntegrationClient, identity.IntegrationClientId.Value.ToString()));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, ApiTokenAuthDefaults.Scheme));
        var properties = new AuthenticationProperties();
        if (identity.ExpiresAt.HasValue)
            properties.Items[ApiTokenClaimTypes.ExpiresAtProperty] = identity.ExpiresAt.Value.ToUniversalTime().ToString("O");

        return AuthenticateResult.Success(new AuthenticationTicket(principal, properties, ApiTokenAuthDefaults.Scheme));
    }
}
