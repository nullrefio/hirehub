using System.Security.Cryptography;
using System.Text;

namespace Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;

/// <summary>SHA-256 of an opaque candidate sign-in token, lowercase hex (64 chars) — the only form
/// of the token that is ever stored (CandidateLoginToken.TokenHash). The token is 256 bits of
/// randomness, so a plain unsalted hash is enough: there is nothing to brute-force.</summary>
public static class CandidateLoginTokenHasher
{
    public static string Hash(string token)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
