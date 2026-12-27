using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

namespace Nullref.HireHub.Services.Core.Tests.Features.Analytics.Services;

/// <summary>Chunk 65a, Decision 9: the one extension-rate count shared by the booked-GP report and the client scorecard. The window is 64a's: not Cancelled, EndDate in [today - 365, today - 1].</summary>
public class ExtensionRateQueriesTests : BoardSignalsTestBase
{
    private static readonly DateOnly Today = new(2026, 10, 29);

    private Guid Ended(World world, DateOnly endDate, bool extended = false, Guid? facilityId = null, AssignmentStatusConstants? stored = null)
    {
        var ticket = SeedTicket(world, candidateId: SeedCandidate("Nurse", Guid.NewGuid().ToString("N")[..6]));
        var id = SeedAssignment(ticket, endDate.AddDays(-30), endDate, stored);
        using var context = OpenTenantContext();
        context.Assignment.Single(x => x.Id == id).FacilityId = facilityId;
        if (extended)
            context.AssignmentExtension.Add(new TenantEntity.AssignmentExtension { AssignmentId = id, PreviousEndDate = endDate.AddDays(-14), NewEndDate = endDate, CreatedByUserId = Guid.NewGuid() });
        context.SaveChanges();
        return id;
    }

    private async Task<List<EndedAssignment>> Load()
    {
        using var context = OpenTenantContext();
        return await ExtensionRateQueries.Load(context, context.Ticket.AsQueryable(), Today);
    }

    [Fact]
    public async Task TheWindowIsTodayMinus365ThroughYesterday_AndACancelledAssignmentIsLeftOut()
    {
        var world = SeedWorld();
        var edgeIn = Ended(world, Today.AddDays(-365));
        var yesterday = Ended(world, Today.AddDays(-1));
        Ended(world, Today.AddDays(-366));
        Ended(world, Today);
        Ended(world, Today.AddDays(20));
        Ended(world, Today.AddDays(-10), stored: AssignmentStatusConstants.Cancelled);
        var endedEarly = Ended(world, Today.AddDays(-10), stored: AssignmentStatusConstants.EndedEarly);

        var rows = await Load();

        Assert.Equal(new[] { edgeIn, yesterday, endedEarly }.Order(), rows.Select(x => x.AssignmentId).Order());
    }

    [Fact]
    public async Task AnAssignmentIsExtended_WhenItHasAtLeastOneExtension_AndEachClientIsCountedApartFromTheAgency()
    {
        var world = SeedWorld();
        var (cedar, cedarFacility) = SeedClientWithFacility("Cedar");
        var (gorge, gorgeFacility) = SeedClientWithFacility("Gorge");
        Ended(world, Today.AddDays(-20), extended: true, facilityId: cedarFacility);
        Ended(world, Today.AddDays(-30), extended: true, facilityId: cedarFacility);
        Ended(world, Today.AddDays(-40), facilityId: cedarFacility);
        Ended(world, Today.AddDays(-50), facilityId: gorgeFacility);
        Ended(world, Today.AddDays(-60), extended: true);   // no facility: no client

        var rows = await Load();

        Assert.Equal((5, 3), ExtensionRateQueries.Count(rows, null, allClients: true));
        Assert.Equal((3, 2), ExtensionRateQueries.Count(rows, cedar, allClients: false));
        Assert.Equal((1, 0), ExtensionRateQueries.Count(rows, gorge, allClients: false));
        Assert.Equal((1, 1), ExtensionRateQueries.Count(rows, null, allClients: false));
        Assert.Equal(BookedGpRules.ExtensionRate(5, 3), BookedGpRules.ExtensionRate(rows.Count, rows.Count(x => x.WasExtended)));
    }

    [Fact]
    public void Count_OverNoRows_IsZeroZero()
        => Assert.Equal((0, 0), ExtensionRateQueries.Count([], Guid.NewGuid(), allClients: false));
}
