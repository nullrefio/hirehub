using System.Security.Cryptography;
using System.Text;
using Nullref.HireHub.Infrastructure;

namespace Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;

/// <summary>
/// The opaque mobile refresh token <c>{tenantSlug}.{base64url(random32)}</c> (MOBILE-APP-PLAN.md section 3.4). The slug lets the
/// anonymous refresh endpoint pick the tenant schema without a lookup table; the secret is 256 random bits, so only its plain
/// SHA-256 (lowercase hex, 64 chars) is stored (MobileSession.RefreshTokenHash).
/// </summary>
public static class MobileRefreshToken
{
    public static string Create(string tenantSlug) => $"{tenantSlug}.{OpaqueTokenGenerator.Generate()}";

    /// <summary>Splits off the tenant slug. False for anything that is not <c>slug.secret</c> (the base64url secret never contains a dot,
    /// so the last dot is the separator).</summary>
    public static bool TryGetSlug(string? token, out string slug)
    {
        slug = string.Empty;
        if (string.IsNullOrWhiteSpace(token))
            return false;

        var dot = token.LastIndexOf('.');
        if (dot <= 0 || dot == token.Length - 1)
            return false;

        slug = token[..dot];
        return true;
    }

    public static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
