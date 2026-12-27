using System.Reflection;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Queue.Models;
using Nullref.HireHub.Services.Core.Features.Queue.Services;
using Nullref.HireHub.Services.Core.Features.Wallboard.Models;
using Nullref.HireHub.Services.Core.Features.Wallboard.Services;
using Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Wallboard;

/// <summary>
/// Chunk 68d: the wallboard's "Placement map" payload for the staff board and the kiosk. The clock is the board-signals one (2026-09-30). The payload is facility names, states, points and counts only: a reflection test pins that the model types have no money,
/// no candidate name, no home location and no arc, and the kiosk leaves out every confidential job.
/// </summary>
public class WallboardPlacementMapTests : PlacementMapTestBase
{
    private static readonly DateOnly Today = new(2026, 9, 30);
    private static readonly PermissionConstants[] ViewerPermissions = [PermissionConstants.ViewCandidates, PermissionConstants.ViewKanbanBoard];

    private sealed class NoQueues : IQueueService
    {
        public Task<List<QueueCountModel>> GetKioskCounts() => Task.FromResult(new List<QueueCountModel>());
        public Task<QueueCountsModel> GetCounts(bool mine = false, Guid? clientId = null) => Task.FromResult(new QueueCountsModel { Mine = mine });
        public Task<PaginatedResponseModel<QueueItemModel>> List(QueueKindConstants kind, QueueListQueryModel query) => throw new NotSupportedException();
        public Task<PaginatedResponseModel<QueueItemModel>> ListSavedView(Guid savedViewId, QueueListQueryModel query) => throw new NotSupportedException();
    }

    private WallboardService Wallboard() => GetService<WallboardService>(GetJobAuthorizationService(), BuildUserAccounts(), new NoQueues());

    [Fact]
    public void TheMapModels_HaveNoMoney_NoPersonalData_NoHomeLocation_AndNoArc()
    {
        var types = new[] { typeof(WallboardPlacementMapModel), typeof(WallboardPlacementFacilityModel) };
        var properties = types.SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)).ToList();

        Assert.DoesNotContain(properties, p => (Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType) == typeof(decimal));
        Assert.DoesNotContain(properties, p => (Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType) == typeof(float));
        Assert.DoesNotContain(properties, p => p.Name.EndsWith("Name", StringComparison.Ordinal) && !(p.DeclaringType == typeof(WallboardPlacementFacilityModel) && p.Name == "Name"));
        Assert.DoesNotContain(properties, p => p.Name.Contains("Candidate", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Home", StringComparison.OrdinalIgnoreCase)
            || p.Name.Contains("Arc", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Flow", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Rate", StringComparison.OrdinalIgnoreCase)
            || p.Name.Contains("Profit", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Pay", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Bill", StringComparison.OrdinalIgnoreCase));
        // Only these properties exist at all; adding one is a decision to review against the kiosk rule.
        Assert.Equal(
            ["EndingBand", "Facilities", "HeadsNow", "Latitude", "Longitude", "Name", "OpenOpenings", "State", "TotalHeads", "TotalOpenOpenings", "UnmappedFacilityCount"],
            properties.Select(p => p.Name).OrderBy(x => x, StringComparer.Ordinal));
    }

    [Fact]
    public async Task AnEmptyTenant_HasAnEmptyMap_ForStaffAndKiosk()
    {
        SignInAsUserWithPermissions(ViewerPermissions);

        var staff = (await Wallboard().GetAt(Now)).PlacementMap;
        var kiosk = (await Wallboard().GetForKioskAt(Now)).PlacementMap;

        Assert.Equal((0, 0, 0), (staff.TotalHeads, staff.TotalOpenOpenings, staff.UnmappedFacilityCount));
        Assert.Empty(staff.Facilities);
        Assert.Empty(kiosk.Facilities);
    }

    [Fact]
    public async Task TheMap_HasFacilityNamesStatesPointsAndCounts_ForStaffAndKioskAlike()
    {
        SignInAsUserWithPermissions(ViewerPermissions);
        var world = SeedWorld();
        var riverside = SeedFacility("Riverside", "OR", 45.5, -122.6);
        var mobile = SeedFacility("Mobile Clinic Unit", "OR");
        PlaceAt(world, Today, riverside, 10, homeState: "WA");
        PlaceAt(world, Today, riverside, 25);
        PlaceAt(world, Today, mobile, 90);
        var job = SeedJobAt(world, riverside);
        OpenOrder(job);

        var staff = (await Wallboard().GetAt(Now)).PlacementMap;
        var kiosk = (await Wallboard().GetForKioskAt(Now)).PlacementMap;

        Assert.Equal((3, 1, 1), (staff.TotalHeads, staff.TotalOpenOpenings, staff.UnmappedFacilityCount));
        var row = staff.Facilities[0];
        Assert.Equal(("Riverside", "OR", 45.5, -122.6, 2, 1, PlacementEndingBandConstants.Within14Days), (row.Name, row.State, row.Latitude, row.Longitude, row.HeadsNow, row.OpenOpenings, row.EndingBand));
        Assert.Null(staff.Facilities[1].Latitude);
        // No confidential jobs: the same numbers for both audiences.
        Assert.Equal((staff.TotalHeads, staff.TotalOpenOpenings, staff.UnmappedFacilityCount), (kiosk.TotalHeads, kiosk.TotalOpenOpenings, kiosk.UnmappedFacilityCount));
        Assert.Equal(staff.Facilities.Select(x => (x.Name, x.HeadsNow, x.OpenOpenings, x.EndingBand)), kiosk.Facilities.Select(x => (x.Name, x.HeadsNow, x.OpenOpenings, x.EndingBand)));
    }

    [Fact]
    public async Task TheKiosk_LeavesOutEveryConfidentialJob_AStaffMemberWithAccessSeesIt()
    {
        var viewer = SignInAsUserWithPermissions(ViewerPermissions);
        var world = SeedWorld();
        var facility = SeedFacility("Riverside", "OR", 45.5, -122.6);
        var secret = SeedJobAt(world, facility, confidential: true);
        PlaceAt(world, Today, facility, 20, jobId: secret);
        OpenOrder(secret);
        PlaceAt(world, Today, facility, 20);
        GrantJobRole(secret, viewer);

        var kiosk = (await Wallboard().GetForKioskAt(Now)).PlacementMap;
        var staff = (await Wallboard().GetAt(Now)).PlacementMap;

        Assert.Equal((1, 0), (kiosk.TotalHeads, kiosk.TotalOpenOpenings));
        Assert.Equal((2, 1), (staff.TotalHeads, staff.TotalOpenOpenings));
    }

    [Fact]
    public async Task StaffWithoutAccessToAConfidentialJob_DoNotSeeIt()
    {
        SignInAsUserWithPermissions(ViewerPermissions);
        var world = SeedWorld();
        var facility = SeedFacility("Riverside", "OR", 45.5, -122.6);
        var secret = SeedJobAt(world, facility, confidential: true);
        PlaceAt(world, Today, facility, 20, jobId: secret);
        OpenOrder(secret);

        var staff = (await Wallboard().GetAt(Now)).PlacementMap;

        Assert.Equal((0, 0), (staff.TotalHeads, staff.TotalOpenOpenings));
        Assert.Empty(staff.Facilities);
    }
}
