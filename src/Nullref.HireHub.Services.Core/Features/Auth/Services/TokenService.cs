using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using static Nullref.Common.ModelBases.CommonExtensions;

namespace Nullref.HireHub.Services.Core.Features.Auth.Services;

public interface ITokenService
{
    (string AccessToken, DateTime ExpiresAtUtc) CreateToken(Guid userId, string email);

    /// <summary>The same staff JWT (same claims, signing key, issuer and audience) with an explicit lifetime and optional extra claims.
    /// The mobile app uses it for its short-lived access token (Mobile:AccessTokenMinutes) and adds the session-id claim.</summary>
    (string AccessToken, DateTime ExpiresAtUtc) CreateToken(Guid userId, string email, TimeSpan lifetime, IEnumerable<Claim>? extraClaims = null);
}

/// <summary>
/// Mints HireHub's own local JWTs (no external IdP — CONVENTIONS.md §5, adapted from
/// northwindtherapy's TokenService). The token carries Sub/NameIdentifier (UserId) and Email only
/// — TenantId is deliberately NOT put in the token: it's resolved per-request by
/// UserFederationMiddleware from UserMapping (RestApi/Middleware), so a user's tenant can change
/// (or a mapping be revoked) without needing to reissue their token.
/// </summary>
[ScopedLifetime]
public class TokenService : ITokenService
{
    private readonly JwtSettings _settings;

    public TokenService(JwtSettings settings)
    {
        _settings = settings.ThrowIfArgumentNull();
    }

    public (string AccessToken, DateTime ExpiresAtUtc) CreateToken(Guid userId, string email)
        => CreateToken(userId, email, TimeSpan.FromDays(_settings.ExpirationDays <= 0 ? 30 : _settings.ExpirationDays));

    public (string AccessToken, DateTime ExpiresAtUtc) CreateToken(Guid userId, string email, TimeSpan lifetime, IEnumerable<Claim>? extraClaims = null)
    {
        var expiresAtUtc = DateTime.UtcNow.Add(lifetime);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(JwtRegisteredClaimNames.Email, email),
            new(ClaimTypes.Email, email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };
        if (extraClaims != null)
            claims.AddRange(extraClaims);

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_settings.SigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            expires: expiresAtUtc,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAtUtc);
    }
}
