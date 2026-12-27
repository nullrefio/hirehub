namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>
/// Chunk 52e: the optional <c>savedViewId</c> on the board and on its card signals. Both go through <c>SavedViewTicketFilter</c>, so the same
/// view keeps the same tickets in both, a view the caller may not use (someone else's private view, or one that does not exist) is a
/// KeyNotFoundException (a 404 at the API), and no view means the board exactly as before.
/// </summary>
public class BoardSavedViewTests : BoardSignalsTestBase
{
    private async Task<List<Guid>> BoardIds(Guid? savedViewId = null)
        => (await GetTicketService().ListBoard(savedViewId)).Items.Select(x => x.Id).OrderBy(x => x).ToList();

    private async Task<List<Guid>> SignalIds(Guid? savedViewId = null)
        => (await BuildService().ListSignals(Now, savedViewId: savedViewId)).Items.Select(x => x.TicketId).OrderBy(x => x).ToList();

    private (World World, Guid OnA, Guid OnB, Guid JobB) SeedTwoJobs()
    {
        var world = SeedWorld();
        var jobB = SeedJob(world, title: "Job B");
        return (world, SeedTicket(world), SeedTicket(world, jobId: jobB), jobB);
    }

    [Fact]
    public async Task NoView_ReturnsEveryTicket_OnBoardAndSignals()
    {
        SignInAsAdmin();
        var (_, onA, onB, _) = SeedTwoJobs();

        var expected = new[] { onA, onB }.OrderBy(x => x).ToList();
        Assert.Equal(expected, await BoardIds());
        Assert.Equal(expected, await SignalIds());
    }

    [Fact]
    public async Task TenantSharedView_OwnedBySomeoneElse_NarrowsBoardAndSignalsToTheSameTickets()
    {
        SignInAsAdmin();
        var (world, onA, _, _) = SeedTwoJobs();
        var view = SeedJobView(world.JobId, SavedViewShareScopeConstants.Tenant);

        Assert.Equal([onA], await BoardIds(view));
        Assert.Equal(await BoardIds(view), await SignalIds(view));
    }

    [Fact]
    public async Task OwnPrivateView_Works_OnBoardAndSignals()
    {
        var me = SignInAsAdmin();
        var (_, _, onB, jobB) = SeedTwoJobs();
        var view = SeedJobView(jobB, SavedViewShareScopeConstants.Private, ownerUserId: me);

        Assert.Equal([onB], await BoardIds(view));
        Assert.Equal([onB], await SignalIds(view));
    }

    [Fact]
    public async Task SomeoneElsesPrivateView_IsNotFound_OnBoardAndSignals()
    {
        SignInAsAdmin();
        var (world, _, _, _) = SeedTwoJobs();
        var theirs = SeedJobView(world.JobId, SavedViewShareScopeConstants.Private, ownerUserId: Guid.NewGuid());

        await Assert.ThrowsAsync<KeyNotFoundException>(() => GetTicketService().ListBoard(theirs));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => BuildService().ListSignals(Now, savedViewId: theirs));
    }

    [Fact]
    public async Task UnknownView_IsNotFound_OnBoardAndSignals()
    {
        SignInAsAdmin();
        SeedTwoJobs();

        await Assert.ThrowsAsync<KeyNotFoundException>(() => GetTicketService().ListBoard(Guid.NewGuid()));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => BuildService().ListSignals(Now, savedViewId: Guid.NewGuid()));
    }

    [Fact]
    public async Task View_NeverWidensPastVisibility_ConfidentialJobStaysHidden()
    {
        // A caller without ViewConfidentialJobs must not see a confidential job's ticket even when the view asks for exactly that job.
        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        var world = SeedWorld();
        var secret = SeedJob(world, confidential: true, title: "Secret");
        SeedTicket(world, jobId: secret);
        var view = SeedJobView(secret);

        Assert.Empty(await BoardIds(view));
        Assert.Empty(await SignalIds(view));
    }

    [Fact]
    public async Task Board_AndSignals_AgreeForEveryView()
    {
        SignInAsAdmin();
        var (world, _, _, jobB) = SeedTwoJobs();
        SeedTicket(world, stageId: world.NoTargetStageId, jobId: jobB);
        foreach (var view in new[] { SeedJobView(world.JobId), SeedJobView(jobB) })
            Assert.Equal(await BoardIds(view), await SignalIds(view));
    }
}
