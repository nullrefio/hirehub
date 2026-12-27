using System.Text.RegularExpressions;

namespace Nullref.HireHub.Services.Core.Features.Email.Utilities;

/// <summary>
/// The fixed, validated token allow-list every EmailTemplate Subject/Body (and every ad-hoc
/// TicketEmailService.Send Subject/Body) is checked against (TIER0-CHUNK9-SPEC.md §0 Decision 5)
/// — no expression language, no per-recipient personalisation beyond these four tokens. Shared
/// by EmailTemplateService (save-time validation) and TicketEmailService (defensive re-validation
/// of an ad-hoc send) so the two never drift apart — extracted here rather than duplicated in
/// both places, per the spec's own §6 instruction.
/// </summary>
public static class EmailTemplateTokens
{
    public static readonly string[] Allowed =
    [
        "candidate.first_name",
        "candidate.last_name",
        "job.title",
        "company.name",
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
