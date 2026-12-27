using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Models;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Geography.Utilities;

/// <summary>One candidate found by a radius search: the id, whole straight-line miles from the origin and the home ZIP centre (the only point ever exposed).</summary>
public readonly record struct NearCandidate(Guid Id, int Miles, GeoPoint Point);

/// <summary>
/// Radius search over candidates (Chunk 68c, DATA-INSIGHTS-CHUNK68-SPEC.md section 6): a latitude/longitude box prefilter in SQL (the indexed home point columns), then the exact test in memory. The test is on WHOLE miles
/// (<see cref="GeoPoints.Miles"/>, the number every screen prints), inclusive, so "within 50" never lists someone the screen says is 51 mi away and a candidate printed as 50 mi is within 50. A candidate with no home point
/// is never found (the SQL box excludes nulls).
/// </summary>
public static class GeoSearch
{
    /// <summary>Slack added to the radius for the SQL box only, so rounding up to a whole mile and float noise never lose a boundary row; the exact test is still the radius.</summary>
    private const double BoxSlackMiles = 1.5d;

    /// <summary>The company's local radius in miles, or null when the setting is off (or there is no company row yet).</summary>
    public static async Task<int?> LocalRadius(TenantDataContextType context)
        => (await context.Company.AsNoTracking().Select(x => x.LocalRadiusMiles).Take(1).ToListAsync()).FirstOrDefault();

    /// <summary>True when <paramref name="miles"/> is within the local radius (inclusive); false when the radius is off.</summary>
    public static bool IsLocal(int miles, int? radius) => radius is { } r && miles <= r;

    /// <summary>Every candidate whose home ZIP centre is within <paramref name="miles"/> whole miles of <paramref name="origin"/>, nearest first (ties by id; callers re-sort).</summary>
    public static async Task<List<NearCandidate>> CandidatesWithin(TenantDataContextType context, GeoPoint origin, int miles)
    {
        var (minLat, maxLat, minLon, maxLon) = GeoMath.BoundingBox(origin, miles + BoxSlackMiles);
        var rows = await context.Candidate.AsNoTracking()
            .Where(x => x.HomeLatitude >= minLat && x.HomeLatitude <= maxLat && x.HomeLongitude >= minLon && x.HomeLongitude <= maxLon)
            .Select(x => new { x.Id, x.HomeLatitude, x.HomeLongitude })
            .ToListAsync();

        var found = new List<NearCandidate>();
        foreach (var row in rows)
        {
            if (GeoPoints.Of(row.HomeLatitude, row.HomeLongitude) is not { } point)
                continue;
            var distance = GeoPoints.Miles(origin, point);
            if (distance <= miles)
                found.Add(new NearCandidate(row.Id, distance, point));
        }

        return found.OrderBy(x => x.Miles).ThenBy(x => x.Id).ToList();
    }

    /// <summary>The origin of a candidate-list near filter: a facility's point (404 <c>facility_not_found</c>; 422 <c>facility_zip_unknown</c> when it has no recognised ZIP) or a ZIP's centre (422 <c>zip_not_recognised</c>).</summary>
    public static async Task<GeoPoint> ResolveOrigin(TenantDataContextType context, IZipCentroids centroids, Guid? facilityId, string? zip)
    {
        if (facilityId is { } id)
        {
            var facility = await context.Facility.AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => new { x.Latitude, x.Longitude, x.PostalCode })
                .FirstOrDefaultAsync()
                ?? throw new CodedNotFoundException("facility_not_found", "That facility does not exist.");
            return GeoPoints.ForFacility(facility.Latitude, facility.Longitude, facility.PostalCode, centroids)
                ?? throw new CodedUnprocessableException("facility_zip_unknown", "That facility has no recognised ZIP, so there is no distance to measure from. Add its ZIP on the client page.");
        }

        return centroids.Find(zip)
            ?? throw new CodedUnprocessableException("zip_not_recognised", "That ZIP is not one we can place on the map.");
    }
}
