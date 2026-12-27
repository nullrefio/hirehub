using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Audit.Services;
using Nullref.HireHub.Services.Core.Features.Client.Models;
using Nullref.HireHub.Services.Core.Features.Client.Services;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Client;

/// <summary>Chunk 68a: a facility's coordinates are derived from its ZIP on every write (create, update, ClientService.Apply), cleared with it, and readers fall back to an in-memory ZIP lookup when the stored point is null.</summary>
public class FacilityPointTests : BoardSignalsTestBase
{
    private ClientService Service() => GetService<ClientService>(GetJobAuthorizationService(), GetService<AuditService>());

    private async Task<Guid> NewClient()
    {
        SignInAsAdmin();
        return (await Service().Create(new SaveClientModel { Name = "Mercy Health", Kind = ClientKindConstants.HealthSystem })).Id;
    }

    private TenantEntity.Facility Row(Guid id)
    {
        using var context = OpenTenantContext();
        return context.Facility.AsNoTracking().Single(x => x.Id == id);
    }

    [Fact]
    public async Task CreateAndUpdate_DeriveThePointFromTheZip_AndAnUnknownOrMissingZipHasNone()
    {
        var clientId = await NewClient();

        var created = await Service().CreateFacility(clientId, new SaveFacilityModel { Name = "Portland General", State = "OR", PostalCode = " 97201 " });
        var row = Row(created.Id);
        Assert.Equal(ZipCentroids.Shared.Find("97201")!.Value.Latitude, row.Latitude);
        Assert.Equal(ZipCentroids.Shared.Find("97201")!.Value.Longitude, row.Longitude);
        Assert.True(created.HasPoint);

        var moved = await Service().UpdateFacility(clientId, created.Id, new SaveFacilityModel { Name = "Portland General", State = "WA", PostalCode = "98104" });
        Assert.Equal(ZipCentroids.Shared.Find("98104")!.Value.Latitude, Row(created.Id).Latitude);
        Assert.True(moved.HasPoint);

        var unknown = await Service().UpdateFacility(clientId, created.Id, new SaveFacilityModel { Name = "Portland General", PostalCode = "99999" });
        Assert.Null(Row(created.Id).Latitude);
        Assert.Null(Row(created.Id).Longitude);
        Assert.False(unknown.HasPoint);

        var none = await Service().CreateFacility(clientId, new SaveFacilityModel { Name = "Mobile Clinic Unit" });
        Assert.Null(Row(none.Id).Latitude);
        Assert.False(none.HasPoint);
    }

    [Fact]
    public async Task ZipPlusFourText_StillResolves()
    {
        var clientId = await NewClient();

        var created = await Service().CreateFacility(clientId, new SaveFacilityModel { Name = "Portland General", PostalCode = "97201-1234" });

        Assert.NotNull(Row(created.Id).Latitude);
    }

    [Fact]
    public async Task AFacilityCreatedByNameWithAZipButNoStoredPoint_ReadsAsHavingOne_WithoutAnyWrite()
    {
        var clientId = await NewClient();
        var created = await Service().CreateFacility(clientId, new SaveFacilityModel { Name = "Portland General", PostalCode = "97201" });
        using (var context = OpenTenantContext())
        {
            var facility = context.Facility.Single(x => x.Id == created.Id);
            facility.Latitude = null;
            facility.Longitude = null;
            context.SaveChanges();
        }

        var listed = (await Service().ListFacilities(clientId, includeInactive: false)).Items.Single();

        Assert.True(listed.HasPoint);
        Assert.Null(Row(created.Id).Latitude);
    }
}
