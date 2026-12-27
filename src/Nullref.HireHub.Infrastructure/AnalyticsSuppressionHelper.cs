namespace Nullref.HireHub.Infrastructure;

/// <summary>
/// Small-N suppression for aggregate analytics rates (TIER0-CHUNK12-SPEC.md §0 Decision 5).
/// Deliberately NOT DemographicDataService.ApplySuppression's complementary/"Other"-folding
/// scheme — that one exists to stop small self-identified demographic groups from being
/// re-identified, where even the group's existence is the sensitive fact. Nothing computed here
/// is a protected category; the goal is purely statistical hygiene (don't show a rate computed
/// from too few data points), so N is always shown in full and only the derived rate is
/// suppressed when N is too small to be meaningful.
/// </summary>
public static class AnalyticsSuppressionHelper
{
    /// <summary>Matches DemographicDataService's own minimum cell size — not a shared constant
    /// across assemblies, a deliberately independent number that happens to agree, since the two
    /// call sites suppress for different reasons and shouldn't be coupled by a shared literal.</summary>
    public const int MinimumSampleSize = 5;

    /// <summary>Returns rate unchanged when n >= MinimumSampleSize, otherwise null. n itself is
    /// never altered — the caller always reports it in full.</summary>
    public static decimal? SuppressRate(int n, decimal? rate)
        => n >= MinimumSampleSize ? rate : null;
}
