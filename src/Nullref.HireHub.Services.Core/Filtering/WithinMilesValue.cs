using System.Globalization;
using System.Text.RegularExpressions;

namespace Nullref.HireHub.Services.Core.Filtering;

/// <summary>The value grammar of <c>FilterFieldConstants.WithinMilesOf</c> (Chunk 68c): whole miles ("50"), or miles from a ZIP ("50@97201"). <see cref="FilterNodeModel"/> validates the same shape.</summary>
public static class WithinMilesValue
{
    private static readonly Regex Shape = new(@"^(\d{1,4})(?:@(\d{5}))?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>True for "50" (zip null) or "50@97201"; miles must be 1 to <see cref="FilterNodeModel.MaxFilterMiles"/>.</summary>
    public static bool TryParse(string? value, out int miles, out string? zip)
    {
        miles = 0;
        zip = null;
        var match = Shape.Match(value?.Trim() ?? string.Empty);
        if (!match.Success)
            return false;
        miles = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        if (miles < 1 || miles > FilterNodeModel.MaxFilterMiles)
            return false;
        zip = match.Groups[2].Success ? match.Groups[2].Value : null;
        return true;
    }
}
