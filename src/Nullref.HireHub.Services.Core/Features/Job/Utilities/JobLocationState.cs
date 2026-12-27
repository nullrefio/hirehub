using System.Text.RegularExpressions;

namespace Nullref.HireHub.Services.Core.Features.Job.Utilities;

/// <summary>
/// Chunk 55d (reusable by 53c's licence map): the US state a job is in, read from the END of the free-text <c>Job.Location</c>. A location is free text ("Austin, TX", "Remote - US"), so this is a conservative parse and
/// never a guess: it returns a state only when the location ends in a two-letter code that is one of the 50 states or DC, optionally followed by a ZIP code (<c>12345</c> or <c>12345-6789</c>), and otherwise null
/// (the demand grid then counts the job under "Unknown state").
///
/// <list type="bullet">
/// <item>"Portland, OR", "Portland, OR 97201", "Portland,OR", "Portland, or" (after a comma any case is read as a code), "Portland OR" and "Portland OR 97201" (without a comma the code must be upper case, so "work from home or" is not Oregon).</item>
/// <item>"Washington, DC" and "Washington DC" are DC. "Washington, D.C." is not recognised.</item>
/// <item>Full state names ("Portland, Oregon"), territories ("San Juan, PR"), "Remote - US", a state in the middle of the text ("Austin, TX (hybrid)") and empty text give null.</item>
/// </list>
/// </summary>
public static class JobLocationState
{
    /// <summary>The 50 states and the District of Columbia.</summary>
    public static readonly IReadOnlySet<string> Codes = new HashSet<string>(StringComparer.Ordinal)
    {
        "AL", "AK", "AZ", "AR", "CA", "CO", "CT", "DE", "DC", "FL", "GA", "HI", "ID", "IL", "IN", "IA", "KS", "KY", "LA", "ME", "MD", "MA", "MI", "MN", "MS", "MO", "MT",
        "NE", "NV", "NH", "NJ", "NM", "NY", "NC", "ND", "OH", "OK", "OR", "PA", "RI", "SC", "SD", "TN", "TX", "UT", "VT", "VA", "WA", "WV", "WI", "WY",
    };

    private static readonly Regex TrailingState = new(
        @"(?<lead>^|,\s*|\s+)(?<code>[A-Za-z]{2})\.?(?:\s+\d{5}(?:-\d{4})?)?\s*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(250));

    /// <summary>The upper-case two-letter code, or null when the location does not end in one (see the class comment).</summary>
    public static string? Parse(string? location)
    {
        if (string.IsNullOrWhiteSpace(location))
        {
            return null;
        }

        Match match;
        try
        {
            match = TrailingState.Match(location.Trim());
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }

        if (!match.Success)
        {
            return null;
        }

        var raw = match.Groups["code"].Value;
        var code = raw.ToUpperInvariant();
        if (!Codes.Contains(code))
        {
            return null;
        }

        // Without a comma in front, only an upper-case code counts ("Portland OR"), so a lower-case "or" at the end of a sentence is never Oregon.
        var afterComma = match.Groups["lead"].Value.Contains(',');
        return afterComma || raw == code ? code : null;
    }
}
