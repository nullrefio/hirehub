using Nullref.HireHub.Geo;

namespace Nullref.HireHub.Services.Core.Features.Geography.Utilities;

/// <summary>Small helpers over stored coordinates (Chunk 68a).</summary>
public static class GeoPoints
{
    /// <summary>The point of two nullable columns; null unless both are present.</summary>
    public static GeoPoint? Of(double? latitude, double? longitude)
        => latitude is { } lat && longitude is { } lon ? new GeoPoint(lat, lon) : null;

    /// <summary>The stored facility point, else the in-memory lookup of its ZIP text (facilities created by name have no stored point, DATA-INSIGHTS-CHUNK68-SPEC.md D8). Never writes.</summary>
    public static GeoPoint? ForFacility(double? latitude, double? longitude, string? postalCode, IZipCentroids centroids)
        => Of(latitude, longitude) ?? centroids.Find(postalCode);

    /// <summary>"about 34 mi", or "same ZIP" for 0 (straight line between ZIP centres, never a driving distance).</summary>
    public static string DistanceText(int miles) => miles <= 0 ? "same ZIP" : $"about {miles} mi";

    /// <summary>Whole straight-line miles between two points (haversine, rounded away from zero).</summary>
    public static int Miles(GeoPoint a, GeoPoint b) => GeoMath.RoundMiles(GeoMath.DistanceMiles(a, b));

    /// <summary>"Gresham, OR" / "Gresham" / "OR"; null when neither is given.</summary>
    public static string? Area(string? city, string? state)
    {
        var parts = new[] { city, state }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).ToList();
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }
}
