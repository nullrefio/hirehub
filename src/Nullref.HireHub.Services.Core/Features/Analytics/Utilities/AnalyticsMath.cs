namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>Plain median helper — no existing Median utility anywhere in this codebase
/// (confirmed by search before writing this), and every one of this chunk's eight reports needs
/// one over a small, already-materialised in-memory list (never over an IQueryable — EF Core's
/// InMemory provider, used throughout this project's tests, has no median translation, and
/// Postgres itself has no evenly-portable median aggregate either), so a plain sort-and-pick
/// implementation is simplest and correct at the data volumes this fixed dashboard targets.</summary>
public static class AnalyticsMath
{
    /// <summary>Null for an empty sequence. Even-count sequences average the two middle values
    /// (the standard definition), consistent regardless of whether values happen to be whole
    /// numbers of days.</summary>
    public static double? Median(IReadOnlyCollection<double> values)
    {
        if (values.Count == 0)
        {
            return null;
        }

        var sorted = values.OrderBy(x => x).ToList();
        var mid = sorted.Count / 2;

        return sorted.Count % 2 == 1
            ? sorted[mid]
            : (sorted[mid - 1] + sorted[mid]) / 2.0;
    }
}
