using Nullref.HireHub.Services.Core.Features.Referral.Utilities;

namespace Nullref.HireHub.Services.Core.Features.CandidateQr.Utilities;

/// <summary>The badge code: the same 12-character base32 alphabet and cryptographic draw as the referral code (60 bits, never derived from anything), valid for <see cref="Lifetime"/>.</summary>
public static class CandidateQrCodes
{
    /// <summary>How long a code resolves.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    /// <summary>A code with less than this left is replaced by a fresh one when the candidate opens "My QR" (so a QR shown at an event never dies mid-scan).</summary>
    public static readonly TimeSpan RenewWhenLessThan = TimeSpan.FromHours(1);

    public static string Generate() => ReferralCodes.Generate();

    /// <summary>The code as stored (trimmed, upper-case, a pasted hyphen or space dropped), or null when what was sent cannot be a code, so no lookup is run for it.</summary>
    public static string? Normalize(string? raw) => ReferralCodes.Normalize(raw);
}
