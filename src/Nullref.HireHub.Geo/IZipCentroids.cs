namespace Nullref.HireHub.Geo;

/// <summary>ZIP (ZCTA) centroid lookup over the embedded Census Gazetteer. In memory, no network.</summary>
public interface IZipCentroids
{
    /// <summary><see cref="UsZip.Zip5"/> then the table; null when the value is malformed or not a ZCTA (PO-box-only ZIPs, 99999).</summary>
    GeoPoint? Find(string? zip);

    /// <summary>Number of ZCTAs loaded.</summary>
    int Count { get; }

    /// <summary>The resource header's source file name, e.g. "2026_Gaz_zcta_national.txt".</summary>
    string SourceVintage { get; }
}
