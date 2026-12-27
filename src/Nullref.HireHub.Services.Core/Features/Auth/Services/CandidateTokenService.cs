using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using static Nullref.Common.ModelBases.CommonExtensions;

namespace Nullref.HireHub.Services.Core.Features.Auth.Services;

/// <summary>Custom claim types carried by a candidate session token (CANDIDATE-HUB-PLAN.md §2.1).
/// Deliberately none of the standard NameIdentifier/Email/hirehub_tenant_id types that the staff
/// middlewares read, so a candidate principal can never be mistaken for a staff user.</summary>
public static class CandidateClaimTypes
{
    public const string Email = "hirehub_candidate_email";
    public const string Tenant = "hirehub_candidate_tenant";
    public const string Slug = "hirehub_candidate_slug";
    public const string TokenUse = "token_use";
    public const string TokenUseCandidate = "candidate";
}

public interface ICandidateTokenService
{
    /// <summary>Mints the candidate session JWT. <paramref name="additionalClaims"/> lets the mobile sign-in stamp the session id it was issued for.</summary>
    (string AccessToken, DateTime ExpiresAtUtc) CreateToken(Guid tenantId, string tenantSlug, string normalizedEmail, IEnumerable<Claim>? additionalClaims = null);
}

/// <summary>
/// Mints the short-lived candidate session JWT (second auth scheme "CandidateBearer"). Separate
/// from <see cref="ITokenService"/> on purpose: own audience, own signing key, own lifetime
/// (JwtSettings.CandidateExpirationMinutes, default 60, no refresh) and custom claims only — the
/// identity of a candidate session is (tenant, normalized email), never a UserAccount.
/// </summary>
[ScopedLifetime]
public class CandidateTokenService : ICandidateTokenService
{
    private readonly JwtSettings _settings;

    public CandidateTokenService(JwtSettings settings)
    {
        _settings = settings.ThrowIfArgumentNull();
    }

    public (string AccessToken, DateTime ExpiresAtUtc) CreateToken(Guid tenantId, string tenantSlug, string normalizedEmail, IEnumerable<Claim>? additionalClaims = null)
    {
        var expiresAtUtc = DateTime.UtcNow.AddMinutes(_settings.CandidateExpirationMinutes <= 0 ? 60 : _settings.CandidateExpirationMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, normalizedEmail),
            new(CandidateClaimTypes.Email, normalizedEmail),
            new(CandidateClaimTypes.Tenant, tenantId.ToString()),
            new(CandidateClaimTypes.Slug, tenantSlug),
            new(CandidateClaimTypes.TokenUse, CandidateClaimTypes.TokenUseCandidate),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };
        if (additionalClaims != null)
            claims.AddRange(additionalClaims);

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_settings.CandidateSigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.CandidateAudience,
            claims: claims,
            expires: expiresAtUtc,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAtUtc);
    }
}
