namespace Nullref.HireHub.Geo;

/// <summary>Great-circle maths between ZIP centroids. Straight-line distance only, never driving distance.</summary>
public static class GeoMath
{
    public const double EarthRadiusMiles = 3958.8;

    private const double DegreesToRadians = Math.PI / 180d;

    /// <summary>Haversine distance in miles.</summary>
    public static double DistanceMiles(GeoPoint a, GeoPoint b)
    {
        var lat1 = a.Latitude * DegreesToRadians;
        var lat2 = b.Latitude * DegreesToRadians;
        var dLat = lat2 - lat1;
        var dLon = (b.Longitude - a.Longitude) * DegreesToRadians;

        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
              + Math.Cos(lat1) * Math.Cos(lat2) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadiusMiles * Math.Asin(Math.Min(1d, Math.Sqrt(h)));
    }

    /// <summary>Whole miles, halves away from zero.</summary>
    public static int RoundMiles(double miles) => (int)Math.Round(miles, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Lat/lon box that contains every point within <paramref name="miles"/> of <paramref name="center"/> (an SQL pre-filter;
    /// the exact test is <see cref="DistanceMiles"/>). Near a pole, or when the box would reach one, the longitude range is
    /// the whole globe. It does not wrap the antimeridian (no ZCTA does): a box past +-180 is simply clamped.
    /// </summary>
    public static (double MinLat, double MaxLat, double MinLon, double MaxLon) BoundingBox(GeoPoint center, double miles)
    {
        var angular = Math.Max(0d, miles) / EarthRadiusMiles;       // radians of arc
        var latRad = center.Latitude * DegreesToRadians;
        var dLat = angular / DegreesToRadians;

        var minLat = Math.Max(-90d, center.Latitude - dLat);
        var maxLat = Math.Min(90d, center.Latitude + dLat);

        double minLon, maxLon;
        if (angular >= Math.PI / 2 - Math.Abs(latRad) || Math.Cos(latRad) < 1e-9)
        {
            minLon = -180d;
            maxLon = 180d;
        }
        else
        {
            var dLon = Math.Asin(Math.Sin(angular) / Math.Cos(latRad)) / DegreesToRadians;
            minLon = Math.Max(-180d, center.Longitude - dLon);
            maxLon = Math.Min(180d, center.Longitude + dLon);
        }

        return (minLat, maxLat, minLon, maxLon);
    }
}
