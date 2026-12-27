using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;

/// <summary>
/// The 6-digit sign-in code that the mobile email carries next to the link (MOBILE-APP-PLAN.md section 3.3). The code has only 10^6 values,
/// so unlike the 256-bit token its hash is salted with the id of the CandidateLoginToken row it belongs to: a copy of the table cannot be
/// attacked with one precomputed list, and the guess budget (5 wrong attempts per row, 3 rows per 15 minutes) is enforced in the service.
/// </summary>
public static class CandidateLoginCode
{
    public const int Length = 6;

    /// <summary>A uniformly random code, zero padded ("004217").</summary>
    public static string Generate() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    /// <summary>Exactly <see cref="Length"/> ASCII digits. Anything else cannot be a code, so it is rejected without touching the database.</summary>
    public static bool IsWellFormed(string? code) => code is { Length: Length } && code.All(char.IsAsciiDigit);

    /// <summary>SHA-256 (lowercase hex, 64 chars) of <c>{rowId}:{code}</c>.</summary>
    public static string Hash(Guid tokenId, string code)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{tokenId:N}:{code}")));

    /// <summary>Constant-time comparison of a presented code against a stored hash.</summary>
    public static bool Matches(Guid tokenId, string code, string? storedHash)
        => storedHash is { Length: 64 }
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(tokenId, code)), Encoding.ASCII.GetBytes(storedHash));
}
