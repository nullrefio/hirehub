using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Geography;

/// <summary>Chunk 68c: helpers for the radius tests. Points are built exactly (due north of a start point by a number of miles), so a boundary case is a real 50.0 mi and not an approximation from two ZIPs.</summary>
public abstract class GeoRadiusTestBase : BoardSignalsTestBase
{
    /// <summary>The centre of 97201 (Portland), the origin most tests measure from.</summary>
    protected static GeoPoint Portland => ZipCentroids.Shared.Find("97201")!.Value;

    /// <summary>A point due north of <paramref name="from"/> by exactly <paramref name="miles"/> (same longitude, so the great-circle distance is the latitude difference).</summary>
    protected static GeoPoint North(GeoPoint from, double miles)
        => new(from.Latitude + (miles / GeoMath.EarthRadiusMiles) * (180d / Math.PI), from.Longitude);

    protected Guid SeedFacilityAt(Guid jobId, GeoPoint? point, string? zip = null, string name = "Cedar Grove Riverside")
    {
        using var context = OpenTenantContext();
        var client = new TenantEntity.Client { Name = $"client-{Guid.NewGuid():N}" };
        context.Client.Add(client);
        var facility = new TenantEntity.Facility { ClientId = client.Id, Name = name, PostalCode = zip, Latitude = point?.Latitude, Longitude = point?.Longitude };
        context.Facility.Add(facility);
        context.Job.Single(x => x.Id == jobId).FacilityId = facility.Id;
        context.SaveChanges();
        return facility.Id;
    }

    protected Guid SeedPerson(string first, string last, GeoPoint? point, string? city = "Gresham", string? state = "OR", string? zip = "97030")
    {
        using var context = OpenTenantContext();
        var candidate = new TenantEntity.Candidate
        {
            FirstName = first, LastName = last, HomeCity = city, HomeState = state, HomePostalCode = point == null ? null : zip,
            HomeLatitude = point?.Latitude, HomeLongitude = point?.Longitude,
        };
        context.Candidate.Add(candidate);
        context.SaveChanges();
        return candidate.Id;
    }

    protected void SetLocalRadius(int? miles)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
        {
            company = new TenantEntity.Company { Name = "Acme" };
            context.Company.Add(company);
        }

        company.LocalRadiusMiles = miles;
        context.SaveChanges();
    }
}
