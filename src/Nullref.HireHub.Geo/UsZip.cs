using System.Text.RegularExpressions;

namespace Nullref.HireHub.Geo;

/// <summary>US ZIP shape rules: <c>^[0-9]{5}(-?[0-9]{4})?$</c> (ASCII digits) after trimming. Pure, no lookup.</summary>
public static partial class UsZip
{
    [GeneratedRegex(@"^([0-9]{5})(?:-?([0-9]{4}))?$", RegexOptions.CultureInvariant)]
    private static partial Regex Shape();

    /// <summary>"97201", "97201-1234" or "972011234" (trimmed) become "97201" / "97201-1234"; anything else is null.</summary>
    public static string? Normalize(string? value)
    {
        var match = Match(value);
        if (match is null)
            return null;
        return match.Groups[2].Success ? $"{match.Groups[1].Value}-{match.Groups[2].Value}" : match.Groups[1].Value;
    }

    /// <summary>The 5-digit ZCTA key of a normalised or free-text value ("97201-1234", " 97201 "), or null when it is not a well-formed ZIP.</summary>
    public static string? Zip5(string? value) => Match(value)?.Groups[1].Value;

    public static bool IsWellFormed(string? value) => Match(value) is not null;

    private static System.Text.RegularExpressions.Match? Match(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var match = Shape().Match(value.Trim());
        return match.Success ? match : null;
    }
}
