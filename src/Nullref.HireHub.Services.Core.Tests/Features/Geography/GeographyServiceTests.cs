using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Geography.Models;
using Nullref.HireHub.Services.Core.Features.Geography.Services;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Geography;

/// <summary>Chunk 68a: GET tickets/{id}/distance: whole straight-line miles between the candidate's home ZIP centre and the job facility's ZIP centre, or the reason there is no number (all five statuses).</summary>
public class GeographyServiceTests : GeoRadiusTestBase
{
    private GeographyService Service() => GetService<GeographyService>(ZipCentroids.Shared, GetJobAuthorizationService());

    private void SeedFacility(Guid jobId, string? zip, double? lat = null, double? lon = null)
    {
        using var context = OpenTenantContext();
        var client = new TenantEntity.Client { Name = $"client-{Guid.NewGuid():N}" };
        context.Client.Add(client);
        var facility = new TenantEntity.Facility { ClientId = client.Id, Name = "Cedar Grove Riverside", PostalCode = zip, Latitude = lat, Longitude = lon };
        context.Facility.Add(facility);
        context.Job.Single(x => x.Id == jobId).FacilityId = facility.Id;
        context.SaveChanges();
    }

    private void SeedHome(Guid candidateId, string? city, string? state, string? zip)
    {
        using var context = OpenTenantContext();
        CandidateHomeLocation.Apply(context.Candidate.Single(x => x.Id == candidateId), city, state, zip, ZipCentroids.Shared);
        context.SaveChanges();
    }

    [Fact]
    public async Task Known_GivesWholeMilesAndTheNames()
    {
        var world = SeedWorld();
        SeedFacility(world.JobId, "97201");
        SeedHome(world.CandidateId, "Seattle", "WA", "98104");
        var ticket = SeedTicket(world);

        var result = await Service().GetTicketDistance(ticket);

        Assert.Equal(TicketDistanceStatusConstants.Known, result.Status);
        Assert.InRange(result.Miles!.Value, 144, 147);
        Assert.Equal("Cedar Grove Riverside", result.FacilityName);
        Assert.Equal("Seattle", result.HomeCity);
        Assert.Equal("WA", result.HomeState);
        Assert.Null(result.IsLocal);
        Assert.Null(result.LocalRadiusMiles);
    }

    [Fact]
    public async Task TheSameZip_IsZeroMiles()
    {
        var world = SeedWorld();
        SeedFacility(world.JobId, "97201");
        SeedHome(world.CandidateId, "Portland", "OR", "97201");

        var result = await Service().GetTicketDistance(SeedTicket(world));

        Assert.Equal(TicketDistanceStatusConstants.Known, result.Status);
        Assert.Equal(0, result.Miles);
    }

    [Fact]
    public async Task NoCandidateZip_WhenTheCandidateHasNone()
    {
        var world = SeedWorld();
        SeedFacility(world.JobId, "97201");

        var result = await Service().GetTicketDistance(SeedTicket(world));

        Assert.Equal(TicketDistanceStatusConstants.NoCandidateZip, result.Status);
        Assert.Null(result.Miles);
    }

    [Fact]
    public async Task CandidateZipUnknown_WhenTheZipIsWellFormedButNotAZcta()
    {
        var world = SeedWorld();
        SeedFacility(world.JobId, "97201");
        SeedHome(world.CandidateId, "Nowhere", "OR", "99999");

        var result = await Service().GetTicketDistance(SeedTicket(world));

        Assert.Equal(TicketDistanceStatusConstants.CandidateZipUnknown, result.Status);
        Assert.Null(result.Miles);
        Assert.Equal("Nowhere", result.HomeCity);
    }

    [Fact]
    public async Task NoFacility_WhenTheJobHasNone()
    {
        var world = SeedWorld();
        SeedHome(world.CandidateId, "Portland", "OR", "97201");

        var result = await Service().GetTicketDistance(SeedTicket(world));

        Assert.Equal(TicketDistanceStatusConstants.NoFacility, result.Status);
        Assert.Null(result.FacilityName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("99999")]
    public async Task FacilityZipUnknown_WhenTheFacilityHasNoZipOrANonZctaOne(string? zip)
    {
        var world = SeedWorld();
        SeedFacility(world.JobId, zip);
        SeedHome(world.CandidateId, "Portland", "OR", "97201");

        var result = await Service().GetTicketDistance(SeedTicket(world));

        Assert.Equal(TicketDistanceStatusConstants.FacilityZipUnknown, result.Status);
        Assert.Equal("Cedar Grove Riverside", result.FacilityName);
    }

    [Fact]
    public async Task AFacilityWithNoStoredPoint_FallsBackToTheZipText()
    {
        var world = SeedWorld();
        SeedFacility(world.JobId, "97201-0001");
        SeedHome(world.CandidateId, "Gresham", "OR", "97030");

        var result = await Service().GetTicketDistance(SeedTicket(world));

        Assert.Equal(TicketDistanceStatusConstants.Known, result.Status);
        Assert.InRange(result.Miles!.Value, 11, 14);
    }

    // ---- the Local flag (Chunk 68c)

    private async Task<TicketDistanceModel> DistanceAt(double miles, int? radius)
    {
        var world = SeedWorld();
        SeedFacilityAt(world.JobId, Portland, "97201");
        var person = SeedPerson("Gia", "Near", North(Portland, miles));
        SetLocalRadius(radius);
        return await Service().GetTicketDistance(SeedTicket(world, candidateId: person));
    }

    [Fact]
    public async Task Local_IsTrueInsideTheRadius_AndCarriesTheRadius()
    {
        var result = await DistanceAt(34, 50);

        Assert.Equal(34, result.Miles);
        Assert.True(result.IsLocal);
        Assert.Equal(50, result.LocalRadiusMiles);
    }

    [Theory]
    [InlineData(49.4, true)]
    [InlineData(50.0, true)]
    [InlineData(50.4, true)]
    [InlineData(50.6, false)]
    [InlineData(80, false)]
    public async Task Local_TheBoundaryIsInclusive_OnTheWholeMilesTheScreenPrints(double miles, bool local)
    {
        var result = await DistanceAt(miles, 50);

        Assert.Equal(local, result.IsLocal);
        Assert.Equal(50, result.LocalRadiusMiles);
    }

    [Fact]
    public async Task Local_NotLocalIsFalse_NotNull_WhenTheRadiusIsOn()
    {
        var result = await DistanceAt(485, 50);

        Assert.False(result.IsLocal);
    }

    [Fact]
    public async Task Local_NullRadiusIsOff_NoFlagAtAll()
    {
        var result = await DistanceAt(12, null);

        Assert.Equal(12, result.Miles);
        Assert.Null(result.IsLocal);
        Assert.Null(result.LocalRadiusMiles);
    }

    [Fact]
    public async Task Local_NoCompanyRow_IsOff()
    {
        var world = SeedWorld();
        SeedFacilityAt(world.JobId, Portland, "97201");
        var person = SeedPerson("Gia", "Near", North(Portland, 5));

        var result = await Service().GetTicketDistance(SeedTicket(world, candidateId: person));

        Assert.Null(result.IsLocal);
        Assert.Null(result.LocalRadiusMiles);
    }

    [Fact]
    public async Task Local_NoMilesMeansNoFlag_EvenWithTheRadiusOn()
    {
        var world = SeedWorld();
        SeedFacilityAt(world.JobId, Portland, "97201");
        SetLocalRadius(50);

        var result = await Service().GetTicketDistance(SeedTicket(world));

        Assert.Equal(TicketDistanceStatusConstants.NoCandidateZip, result.Status);
        Assert.Null(result.IsLocal);
        Assert.Null(result.LocalRadiusMiles);
    }

    [Fact]
    public async Task AnUnknownTicket_Is404()
        => await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().GetTicketDistance(Guid.NewGuid()));

    [Fact]
    public void TheModel_NeverCarriesAZipOrCoordinates()
        => Assert.DoesNotContain(typeof(Nullref.HireHub.Services.Core.Features.Geography.Models.TicketDistanceModel).GetProperties(),
            x => x.Name.Contains("Latitude") || x.Name.Contains("Longitude") || x.Name.Contains("Postal") || x.Name.Contains("Zip"));
}
