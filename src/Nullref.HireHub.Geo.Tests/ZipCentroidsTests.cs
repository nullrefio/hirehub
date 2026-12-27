using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Nullref.HireHub.Geo.Tests;

public class ZipCentroidsTests
{
    private static Stream Gzip(string text)
    {
        var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            gz.Write(Encoding.UTF8.GetBytes(text));
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public void Resource_LoadsAndMatchesItsHeader()
    {
        var shared = ZipCentroids.Shared;
        Assert.Equal(33791, shared.Count);
        Assert.Equal("2026_Gaz_zcta_national.txt", shared.SourceVintage);
    }

    [Fact]
    public void Shared_IsOneInstance() => Assert.Same(ZipCentroids.Shared, ZipCentroids.Shared);

    [Fact]
    public void Find_Portland_IsWhereItShouldBe()
    {
        var p = ZipCentroids.Shared.Find("97201");
        Assert.NotNull(p);
        Assert.Equal(45.5086, p!.Value.Latitude, 2);
        Assert.Equal(-122.6883, p.Value.Longitude, 2);
    }

    [Fact]
    public void Find_UsesTheFirstFiveDigits()
    {
        Assert.Equal(ZipCentroids.Shared.Find("97201"), ZipCentroids.Shared.Find("97201-1234"));
        Assert.Equal(ZipCentroids.Shared.Find("97201"), ZipCentroids.Shared.Find(" 972011234 "));
    }

    [Theory]
    [InlineData("99999")]
    [InlineData("ABCDE")]
    [InlineData("9720")]
    [InlineData("")]
    [InlineData(null)]
    public void Find_ReturnsNull_ForMalformedOrNonZcta(string? zip) => Assert.Null(ZipCentroids.Shared.Find(zip));

    [Fact]
    public void Find_KeepsLeadingZeros_AndPuertoRico()
    {
        Assert.NotNull(ZipCentroids.Shared.Find("00601"));   // Adjuntas PR
        Assert.NotNull(ZipCentroids.Shared.Find("02108"));   // Boston
    }

    [Fact]
    public void FromStream_ParsesTheFormat_AndSkipsCommentLines()
    {
        var c = ZipCentroids.FromStream(Gzip("# source=x.txt rows=2 built=2026-01-01\n00601,18.18062,-66.74993\n\n97201,45.50855,-122.68828\n"));
        Assert.Equal(2, c.Count);
        Assert.Equal("x.txt", c.SourceVintage);
        Assert.Equal(45.50855, c.Find("97201")!.Value.Latitude, 3);
    }

    [Theory]
    [InlineData("# source=x rows=1\n97201,45.5\n")]
    [InlineData("# source=x rows=1\n9720,45.5,-122.6\n")]
    [InlineData("# source=x rows=1\n97201,abc,-122.6\n")]
    [InlineData("# source=x rows=1\n97201,95.0,-122.6\n")]
    [InlineData("# source=x rows=2\n97201,45.5,-122.6\n97201,45.5,-122.6\n")]
    [InlineData("# source=x rows=2\n97201,45.5,-122.6\n")]
    [InlineData("97201,45.5,-122.6\n")]
    public void FromStream_FailsFast_OnBadData(string text) =>
        Assert.Throws<InvalidDataException>(() => ZipCentroids.FromStream(Gzip(text)));

    [Fact]
    public void Installer_RegistersTheSharedInstance()
    {
        var services = new ServiceCollection();
        new GeoInstaller().InstallServices(services, new ConfigurationBuilder().Build());
        var descriptor = Assert.Single(services);
        Assert.Equal(typeof(IZipCentroids), descriptor.ServiceType);
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
        Assert.Same(ZipCentroids.Shared, descriptor.ImplementationInstance);
    }
}
