using System.Security.Cryptography;
using System.Text;

namespace Nullref.HireHub.Services.Core.Features.StaffAction.Services;

/// <summary>SHA-256 of an opaque staff action token, lowercase hex (64 chars) - the only form of the token that is ever stored
/// (StaffActionToken.TokenHash). The token is 256 bits of randomness, so a plain unsalted hash is enough: there is nothing to
/// brute-force. Kept separate from the candidate hasher so the two token kinds can never be confused with each other.</summary>
public static class StaffActionTokenHasher
{
    public static string Hash(string token)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("staff-action:" + token)));
}
