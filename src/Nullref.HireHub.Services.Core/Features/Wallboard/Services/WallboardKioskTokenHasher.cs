using System.Security.Cryptography;
using System.Text;

namespace Nullref.HireHub.Services.Core.Features.Wallboard.Services;

/// <summary>SHA-256 of a wallboard kiosk token, lowercase hex (64 chars): the only form of the token that is ever stored (Company.WallboardKioskTokenHash). The token is 256 bits of randomness (<see cref="OpaqueTokenGenerator"/>), so a plain unsalted hash is
/// enough, same as the API token and staff action token hashers. The prefix keeps the three token kinds from ever being confused with one another.</summary>
public static class WallboardKioskTokenHasher
{
    /// <summary>The longest token worth hashing: a real one is 43 characters. Anything longer is refused without hashing it.</summary>
    public const int MaxTokenLength = 200;

    public static string Hash(string token)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("wallboard-kiosk:" + token)));

    /// <summary>True when <paramref name="token"/> is the token whose hash is <paramref name="storedHash"/>. The hash of what was presented is always computed and always compared with <see cref="CryptographicOperations.FixedTimeEquals"/>, whether or not a stored hash exists, so neither the comparison nor the lookup timing says how close a guess was.</summary>
    public static bool Matches(string? token, string? storedHash)
    {
        var presented = Hash(token is { Length: > 0 and <= MaxTokenLength } ? token : string.Empty);
        var stored = string.IsNullOrEmpty(storedHash) ? new string('0', presented.Length) : storedHash;
        var equal = CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(presented), Encoding.ASCII.GetBytes(stored));
        return equal && !string.IsNullOrEmpty(storedHash) && !string.IsNullOrEmpty(token) && token.Length <= MaxTokenLength;
    }
}
