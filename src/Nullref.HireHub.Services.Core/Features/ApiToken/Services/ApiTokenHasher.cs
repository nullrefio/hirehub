using System.Security.Cryptography;
using System.Text;

namespace Nullref.HireHub.Services.Core.Features.ApiToken.Services;

/// <summary>SHA-256 of a full API token string, lowercase hex (64 chars) - the only form of a
/// token that is ever stored or used as a cache key. Same shape as CandidateLoginTokenHasher: the
/// token carries 256 bits of randomness, so a plain unsalted hash is enough (nothing to brute-force).</summary>
public static class ApiTokenHasher
{
    public static string Hash(string token)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
