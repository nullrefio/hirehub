using System.Security.Cryptography;

namespace Nullref.HireHub.Infrastructure;

/// <summary>Generates an opaque, anonymous public-object token — 256 bits of randomness,
/// URL-safe base64. Generated once at creation, never rotated. Renamed/moved from
/// Services.Core/Features/Interview/Utilities/InterviewSlotOfferTokenGenerator (TIER0-CHUNK10-
/// SPEC.md §0 Decision 5) now that a third, unrelated caller exists (Ticket.PortalToken,
/// TIER0-CHUNK13-SPEC.md §0 Decision 3) alongside InterviewSlotOffer.Token and Offer.Token —
/// a pure rename/move, behaviour byte-for-byte identical.</summary>
public static class OpaqueTokenGenerator
{
    public static string Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }
}
