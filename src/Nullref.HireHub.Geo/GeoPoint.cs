namespace Nullref.HireHub.Geo;

/// <summary>A point on Earth in decimal degrees (WGS84-ish; the Census internal points are NAD83, the difference is far below a ZIP's size).</summary>
public readonly record struct GeoPoint(double Latitude, double Longitude);
