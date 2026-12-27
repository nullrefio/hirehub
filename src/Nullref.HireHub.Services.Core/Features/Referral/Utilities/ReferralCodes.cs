using System.Security.Cryptography;

namespace Nullref.HireHub.Services.Core.Features.Referral.Utilities;

/// <summary>The referral code: 12 characters of upper-case base32 (RFC 4648 alphabet, no 0, 1, 8, 9 so it cannot be misread) drawn from a cryptographic generator, 60 bits, so it cannot be guessed or counted
/// through. The code is the only thing that ties a visit or an application to a referrer, so it is never derived from anything.</summary>
public static class ReferralCodes
{
    public const int Length = 12;
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Generate()
    {
        Span<char> chars = stackalloc char[Length];
        for (var i = 0; i < Length; i++)
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return new string(chars);
    }

    /// <summary>The code as stored (trimmed, upper-case, a pasted hyphen or space dropped), or null when what was sent cannot be a code, so a lookup is never run for it.</summary>
    public static string? Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var code = new string(raw.Where(c => c is not ('-' or ' ')).ToArray()).ToUpperInvariant();
        return code.Length == Length && code.All(Alphabet.Contains) ? code : null;
    }
}
