using Nullref.HireHub.Geo;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Geography.Utilities;

/// <summary>
/// The only writer of a candidate's home location (Chunk 68a, DATA-INSIGHTS-CHUNK68-SPEC.md): city, state and ZIP, plus the ZIP centroid derived from the ZIP. No street address is ever stored.
/// Both methods trim, treat blank as "not given", upper-case the state, normalise the ZIP (<see cref="UsZip.Normalize"/>) and re-derive the point from the ZIP every time the ZIP is written (also when unchanged,
/// so a newer centroid resource corrects old rows on the next save). They do not validate: callers validate first (<see cref="HomeLocationRules"/>).
/// </summary>
public static class CandidateHomeLocation
{
    /// <summary>Sets all three fields as given (a blank one clears it). Coordinates = the centroid of the ZIP (null when there is no ZIP or it is not a ZCTA). Returns true when any stored value changed.</summary>
    public static bool Apply(TenantEntity.Candidate candidate, string? city, string? state, string? postalCode, IZipCentroids centroids)
    {
        var changed = false;
        changed |= Set(candidate.HomeCity, Clean(city), v => candidate.HomeCity = v);
        changed |= Set(candidate.HomeState, Clean(state)?.ToUpperInvariant(), v => candidate.HomeState = v);
        changed |= Set(candidate.HomePostalCode, UsZip.Normalize(postalCode), v => candidate.HomePostalCode = v);
        return DerivePoint(candidate, centroids) | changed;
    }

    /// <summary>Same rules, but a null or blank argument leaves that field alone (the Integration API: "leaving it out does not clear what HireHub holds"). A given ZIP re-derives the point.</summary>
    public static bool Merge(TenantEntity.Candidate candidate, string? city, string? state, string? postalCode, IZipCentroids centroids)
    {
        var changed = false;
        if (Clean(city) is { } c)
            changed |= Set(candidate.HomeCity, c, v => candidate.HomeCity = v);
        if (Clean(state) is { } s)
            changed |= Set(candidate.HomeState, s.ToUpperInvariant(), v => candidate.HomeState = v);
        if (Clean(postalCode) is { } z)
        {
            changed |= Set(candidate.HomePostalCode, UsZip.Normalize(z), v => candidate.HomePostalCode = v);
            changed |= DerivePoint(candidate, centroids);
        }
        return changed;
    }

    private static bool DerivePoint(TenantEntity.Candidate candidate, IZipCentroids centroids)
    {
        var point = centroids.Find(candidate.HomePostalCode);
        var changed = candidate.HomeLatitude != point?.Latitude || candidate.HomeLongitude != point?.Longitude;
        candidate.HomeLatitude = point?.Latitude;
        candidate.HomeLongitude = point?.Longitude;
        return changed;
    }

    private static bool Set(string? current, string? value, Action<string?> assign)
    {
        if (string.Equals(current, value, StringComparison.Ordinal))
            return false;
        assign(value);
        return true;
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
