namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>
/// Chunk 57b: the optional <c>clientId</c> and <c>facilityId</c> on the board and on its card signals (the links from the client page). They go through
/// <c>SavedViewTicketFilter.ApplyScope</c>, so the board and its signals keep the same tickets, they AND with a saved view, and neither means the board exactly as before.
/// </summary>
public class BoardClientScopeTests : BoardSignalsTestBase
{
    private async Task<List<Guid>> BoardIds(Guid? savedViewId = null, Guid? clientId = null, Guid? facilityId = null)
        => (await GetTicketService().ListBoard(savedViewId, clientId, facilityId)).Items.Select(x => x.Id).OrderBy(x => x).ToList();

    private async Task<List<Guid>> SignalIds(Guid? savedViewId = null, Guid? clientId = null, Guid? facilityId = null)
        => (await BuildService().ListSignals(Now, savedViewId: savedViewId, clientId: clientId, facilityId: facilityId)).Items.Select(x => x.TicketId).OrderBy(x => x).ToList();

    private sealed record Seeded(World World, Guid ClientA, Guid FacilityA1, Guid FacilityA2, Guid ClientB, Guid OnA1, Guid OnA2, Guid OnB, Guid OnNone, Guid JobA1);

    private Seeded Seed()
    {
        var world = SeedWorld();
        var a2 = SeedJob(world, title: "A2");
        var b = SeedJob(world, title: "B");
        var none = SeedJob(world, title: "None");
        var (clientA, facilityA1) = SeedClientWithFacility("Client A", "A one", world.JobId);

        Guid facilityA2;
        using (var context = OpenTenantContext())
        {
            var facility = new TenantEntity.Facility { ClientId = clientA, Name = "A two" };
            context.Facility.Add(facility);
            context.Job.Single(x => x.Id == a2).FacilityId = facility.Id;
            context.SaveChanges();
            facilityA2 = facility.Id;
        }

        var (clientB, _) = SeedClientWithFacility("Client B", null, b);
        return new Seeded(world, clientA, facilityA1, facilityA2, clientB, SeedTicket(world), SeedTicket(world, jobId: a2), SeedTicket(world, jobId: b), SeedTicket(world, jobId: none), world.JobId);
    }

    private static List<Guid> Sorted(params Guid[] ids) => ids.OrderBy(x => x).ToList();

    [Fact]
    public async Task NoScope_ReturnsEveryTicket()
    {
        SignInAsAdmin();
        var s = Seed();

        var all = Sorted(s.OnA1, s.OnA2, s.OnB, s.OnNone);
        Assert.Equal(all, await BoardIds());
        Assert.Equal(all, await SignalIds());
    }

    [Fact]
    public async Task ClientId_KeepsTicketsAtAnyFacilityOfTheClient_OnBoardAndSignals()
    {
        SignInAsAdmin();
        var s = Seed();

        Assert.Equal(Sorted(s.OnA1, s.OnA2), await BoardIds(clientId: s.ClientA));
        Assert.Equal(Sorted(s.OnA1, s.OnA2), await SignalIds(clientId: s.ClientA));
        Assert.Equal([s.OnB], await BoardIds(clientId: s.ClientB));
    }

    [Fact]
    public async Task FacilityId_KeepsOneFacility_AndBothTogetherAreAnd()
    {
        SignInAsAdmin();
        var s = Seed();

        Assert.Equal([s.OnA2], await BoardIds(facilityId: s.FacilityA2));
        Assert.Equal([s.OnA2], await SignalIds(facilityId: s.FacilityA2));
        Assert.Equal([s.OnA1], await BoardIds(clientId: s.ClientA, facilityId: s.FacilityA1));
        Assert.Empty(await BoardIds(clientId: s.ClientB, facilityId: s.FacilityA1));
    }

    [Fact]
    public async Task ClientScope_IsAndedWithASavedView()
    {
        SignInAsAdmin();
        var s = Seed();
        var viewOfJobA1 = SeedJobView(s.JobA1, SavedViewShareScopeConstants.Tenant);

        Assert.Equal([s.OnA1], await BoardIds(viewOfJobA1, s.ClientA));
        Assert.Equal([s.OnA1], await SignalIds(viewOfJobA1, s.ClientA));
        Assert.Empty(await BoardIds(viewOfJobA1, s.ClientB));
    }

    [Fact]
    public async Task ClientScope_NeverWidensAccess_AConfidentialJobStaysHidden()
    {
        var world = SeedWorld();
        var secret = SeedJob(world, confidential: true, title: "Secret");
        var (clientId, _) = SeedClientWithFacility("Client A", null, world.JobId, secret);
        var visible = SeedTicket(world);
        var hidden = SeedTicket(world, jobId: secret);

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        Assert.Equal([visible], await BoardIds(clientId: clientId));
        Assert.Equal([visible], await SignalIds(clientId: clientId));

        SignInAsAdmin();
        Assert.Equal(Sorted(visible, hidden), await BoardIds(clientId: clientId));
    }
}
