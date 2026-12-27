using Xunit;

namespace Nullref.HireHub.Geo.Tests;

public class GeoMathTests
{
    private static GeoPoint Zip(string zip) => ZipCentroids.Shared.Find(zip)!.Value;

    [Fact]
    public void SamePoint_IsZero() => Assert.Equal(0d, GeoMath.DistanceMiles(Zip("97201"), Zip("97201")));

    [Fact]
    public void Distance_IsSymmetric() =>
        Assert.Equal(GeoMath.DistanceMiles(Zip("97201"), Zip("98104")), GeoMath.DistanceMiles(Zip("98104"), Zip("97201")), 9);

    [Theory]
    [InlineData("97209", 1.6)]
    [InlineData("97005", 5.7)]
    [InlineData("98660", 11.1)]
    [InlineData("97030", 12.4)]
    [InlineData("97301", 41.5)]
    [InlineData("97031", 53.0)]
    [InlineData("97401", 101.4)]
    [InlineData("98104", 145.5)]
    [InlineData("83712", 349.8)]
    [InlineData("95817", 484.9)]
    [InlineData("85006", 1005.2)]
    [InlineData("78701", 1707.9)]
    [InlineData("10001", 2439.2)]
    public void DistanceFromPortland_MatchesTheCheckedSamples(string zip, double expected)
    {
        var miles = GeoMath.DistanceMiles(Zip("97201"), Zip(zip));
        Assert.InRange(miles, expected - 0.15, expected + 0.15);
    }

    [Fact]
    public void Portland_ToSeattle_IsAbout145() =>
        Assert.InRange(GeoMath.DistanceMiles(Zip("97201"), Zip("98104")), 144, 146);

    [Fact]
    public void Portland_ToHoodRiver_IsAbout53() =>
        Assert.InRange(GeoMath.DistanceMiles(Zip("97201"), Zip("97031")), 52, 54);

    [Theory]
    [InlineData(0.49, 0)]
    [InlineData(0.5, 1)]
    [InlineData(52.5, 53)]
    [InlineData(53.4, 53)]
    public void RoundMiles_HalvesAwayFromZero(double miles, int expected) => Assert.Equal(expected, GeoMath.RoundMiles(miles));

    [Theory]
    [InlineData("97201", 25)]
    [InlineData("97201", 500)]
    [InlineData("10001", 50)]
    [InlineData("99501", 100)]   // Anchorage
    [InlineData("33101", 1)]
    public void BoundingBox_ContainsAPointAtTheRadiusInAllFourDirections(string zip, double miles)
    {
        var c = Zip(zip);
        var box = GeoMath.BoundingBox(c, miles);
        var perDegree = GeoMath.EarthRadiusMiles * Math.PI / 180d;
        var lonScale = Math.Cos(c.Latitude * Math.PI / 180d);
        var points = new[]
        {
            new GeoPoint(c.Latitude + (miles - 0.01) / perDegree, c.Longitude),
            new GeoPoint(c.Latitude - (miles - 0.01) / perDegree, c.Longitude),
            new GeoPoint(c.Latitude, c.Longitude + (miles - 0.01) / (perDegree * lonScale)),
            new GeoPoint(c.Latitude, c.Longitude - (miles - 0.01) / (perDegree * lonScale)),
        };
        foreach (var p in points)
        {
            Assert.True(GeoMath.DistanceMiles(c, p) <= miles);
            Assert.InRange(p.Latitude, box.MinLat, box.MaxLat);
            Assert.InRange(p.Longitude, box.MinLon, box.MaxLon);
        }
    }

    [Fact]
    public void BoundingBox_ContainsEveryZipWithinTheRadius()
    {
        var c = Zip("97201");
        var box = GeoMath.BoundingBox(c, 60);
        var inside = 0;
        foreach (var zip in new[] { "97209", "97005", "98660", "97030", "97301", "97031" })
        {
            var p = Zip(zip);
            if (GeoMath.DistanceMiles(c, p) > 60)
                continue;
            inside++;
            Assert.InRange(p.Latitude, box.MinLat, box.MaxLat);
            Assert.InRange(p.Longitude, box.MinLon, box.MaxLon);
        }
        Assert.Equal(6, inside);
    }

    [Fact]
    public void BoundingBox_NearAPole_SpansAllLongitudes()
    {
        var box = GeoMath.BoundingBox(new GeoPoint(89.9, 10), 100);
        Assert.Equal(-180d, box.MinLon);
        Assert.Equal(180d, box.MaxLon);
        Assert.Equal(90d, box.MaxLat);
    }
}
