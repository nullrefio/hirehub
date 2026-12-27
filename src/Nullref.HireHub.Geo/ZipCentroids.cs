using System.Globalization;
using System.IO.Compression;

namespace Nullref.HireHub.Geo;

/// <summary>
/// The ZCTA centroid table, parsed once from the embedded <c>Data/zcta-centroids.csv.gz</c>. Built by
/// <c>scripts/geo/build_zcta_centroids.py</c> from the Census Gazetteer. Immutable after construction, so safe to share.
/// </summary>
public sealed class ZipCentroids : IZipCentroids
{
    private const string ResourceName = "Nullref.HireHub.Geo.zcta-centroids.csv.gz";

    private static readonly Lazy<ZipCentroids> SharedInstance =
        new(() => Load(), LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly Dictionary<int, (float Lat, float Lon)> _points;

    private ZipCentroids(Dictionary<int, (float Lat, float Lon)> points, string sourceVintage)
    {
        _points = points;
        SourceVintage = sourceVintage;
    }

    /// <summary>The one instance (lazy, thread-safe). The first access parses about 34,000 lines.</summary>
    public static ZipCentroids Shared => SharedInstance.Value;

    public int Count => _points.Count;

    public string SourceVintage { get; }

    public GeoPoint? Find(string? zip)
    {
        var zip5 = UsZip.Zip5(zip);
        if (zip5 is null)
            return null;
        return _points.TryGetValue(int.Parse(zip5, CultureInfo.InvariantCulture), out var p) ? new GeoPoint(p.Lat, p.Lon) : null;
    }

    /// <summary>Parses a gzipped CSV in the resource format. Throws <see cref="InvalidDataException"/> on a malformed line or a row count that disagrees with the header.</summary>
    public static ZipCentroids FromStream(Stream gzipCsv)
    {
        using var gzip = new GZipStream(gzipCsv, CompressionMode.Decompress, leaveOpen: true);
        using var reader = new StreamReader(gzip);

        var points = new Dictionary<int, (float Lat, float Lon)>(34_000);
        string source = string.Empty;
        int? declaredRows = null;
        var lineNo = 0;

        while (reader.ReadLine() is { } line)
        {
            lineNo++;
            if (line.Length == 0)
                continue;
            if (line[0] == '#')
            {
                foreach (var token in line.TrimStart('#', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (token.StartsWith("source=", StringComparison.Ordinal))
                        source = token["source=".Length..];
                    else if (token.StartsWith("rows=", StringComparison.Ordinal)
                             && int.TryParse(token["rows=".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var rows))
                        declaredRows = rows;
                }
                continue;
            }

            var parts = line.Split(',');
            if (parts.Length != 3
                || parts[0].Length != 5
                || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var key)
                || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)
                || !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)
                || lat is < -90f or > 90f || lon is < -180f or > 180f
                || !points.TryAdd(key, (lat, lon)))
                throw new InvalidDataException($"zcta-centroids: malformed or duplicate line {lineNo}.");
        }

        if (declaredRows is null || declaredRows.Value != points.Count)
            throw new InvalidDataException($"zcta-centroids: header declares {declaredRows?.ToString(CultureInfo.InvariantCulture) ?? "no"} rows but {points.Count} were read.");

        return new ZipCentroids(points, source);
    }

    private static ZipCentroids Load()
    {
        using var stream = typeof(ZipCentroids).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        return FromStream(stream);
    }
}
