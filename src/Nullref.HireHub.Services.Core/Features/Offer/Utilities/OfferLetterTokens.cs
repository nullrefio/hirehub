using System.Text.RegularExpressions;

namespace Nullref.HireHub.Services.Core.Features.Offer.Utilities;

/// <summary>
/// The fixed, validated token allow-list every OfferLetterTemplate Subject/Body is checked
/// against (TIER0-CHUNK11B-SPEC.md §0 Decision 6) — its own, deliberately separate allow-list
/// from Chunk 9's EmailTemplateTokens. An offer letter needs offer-specific data
/// (compensation/start date) an email template has no reason to carry; growing
/// EmailTemplateTokens to fit this structurally different surface would be its own kind of scope
/// creep into already-closed work.
/// </summary>
public static class OfferLetterTokens
{
    public static readonly string[] Allowed =
    [
        "candidate.first_name",
        "candidate.last_name",
        "job.title",
        "company.name",
        "offer.compensation",
        "offer.start_date",
    ];

    private static readonly Regex TokenPattern = new(@"\{\{\s*([a-zA-Z0-9_.]+)\s*\}\}", RegexOptions.Compiled);

    /// <summary>Every {{...}} occurrence in text that is NOT in <see cref="Allowed"/>, in the
    /// order found. Empty when text is null/empty or every token found is allowed.</summary>
    public static List<string> FindDisallowedTokens(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        var found = new List<string>();
        foreach (Match match in TokenPattern.Matches(text))
        {
            var token = match.Groups[1].Value;
            if (!Allowed.Contains(token))
                found.Add(token);
        }
        return found;
    }
}
