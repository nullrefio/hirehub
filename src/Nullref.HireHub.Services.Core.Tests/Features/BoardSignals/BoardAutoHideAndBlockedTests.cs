using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>
/// Chunk 52c: the board hides closed cards (Hired, Rejected, Withdrawn) older than Company.BoardHideClosedAfterDays, in ListBoard and in the
/// signals query through the one TicketVisibility helper, and the signals carry IsBlocked / BlockedReason. "Older than N" means exactly N
/// days is still shown; OnHold and Active are never hidden; null means never.
/// </summary>
public class BoardAutoHideAndBlockedTests : BoardSignalsTestBase
{
    private async Task<HashSet<Guid>> SignalIds() => (await BuildService().ListSignals(Now)).Items.Select(x => x.TicketId).ToHashSet();

    // ---- the boundary, on the shared helper with a fixed clock

    [Theory]
    [InlineData(13.0, true)]
    [InlineData(13.99, true)]
    [InlineData(14.0, true)]
    [InlineData(14.01, false)]
    [InlineData(15.0, false)]
    public void ApplyAutoHide_HidesAClosedTicketOnlyWhenItIsOlderThanNDays(double daysInStage, bool shown)
    {
        var world = SeedWorld();
        var hired = SeedTicket(world, world.HiredStageId, daysInStage);
        using var context = OpenTenantContext();

        var ids = TicketVisibility.ApplyAutoHide(context.Ticket.AsNoTracking(), 14, Now).Select(x => x.Id).ToList();

        Assert.Equal(shown, ids.Contains(hired));
    }

    [Fact]
    public void ApplyAutoHide_NullNeverHides_AndOnHoldAndActiveAreNeverHidden()
    {
        var world = SeedWorld();
        var hired = SeedTicket(world, world.HiredStageId, 500);
        var onHold = SeedTicket(world, world.OnHoldStageId, 500);
        var active = SeedTicket(world, world.ActiveStageId, 500);
        using var context = OpenTenantContext();

        Assert.Equal(3, TicketVisibility.ApplyAutoHide(context.Ticket.AsNoTracking(), null, Now).Count());

        var shown = TicketVisibility.ApplyAutoHide(context.Ticket.AsNoTracking(), 1, Now).Select(x => x.Id).ToList();
        Assert.DoesNotContain(hired, shown);
        Assert.Contains(onHold, shown);
        Assert.Contains(active, shown);
    }

    // ---- the signals query

    [Theory]
    [InlineData(13, true)]
    [InlineData(14, true)]
    [InlineData(15, false)]
    public async Task Signals_HideAHiredOrRejectedTicketPastTheCompanySetting(int daysInStage, bool shown)
    {
        SignInAsAdmin();
        SetHideClosedAfterDays(14);
        var world = SeedWorld();
        var hired = SeedTicket(world, world.HiredStageId, daysInStage);
        var rejected = SeedTicket(world, world.RejectedStageId, daysInStage);

        var ids = await SignalIds();

        Assert.Equal(shown, ids.Contains(hired));
        Assert.Equal(shown, ids.Contains(rejected));
    }

    [Fact]
    public async Task Signals_NeverHideAnOnHoldTicket_HoweverOld()
    {
        SignInAsAdmin();
        SetHideClosedAfterDays(1);
        var world = SeedWorld();
        var onHold = SeedTicket(world, world.OnHoldStageId, 400);

        Assert.Contains(onHold, await SignalIds());
    }

    [Fact]
    public async Task Signals_WithANullSetting_NeverHide()
    {
        SignInAsAdmin();
        SetHideClosedAfterDays(null);
        var world = SeedWorld();
        var hired = SeedTicket(world, world.HiredStageId, 3000);

        Assert.Contains(hired, await SignalIds());
    }

    [Fact]
    public async Task Signals_WithNoCompanyRow_UseTheFourteenDayDefault()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var fresh = SeedTicket(world, world.HiredStageId, 13);
        var old = SeedTicket(world, world.HiredStageId, 15);

        var ids = await SignalIds();

        Assert.Contains(fresh, ids);
        Assert.DoesNotContain(old, ids);
    }

    [Fact]
    public async Task Signals_OfAnActiveTicket_AreNeverHiddenByAge()
    {
        SignInAsAdmin();
        SetHideClosedAfterDays(1);
        var world = SeedWorld();
        var active = SeedTicket(world, world.ActiveStageId, 90);

        Assert.Contains(active, await SignalIds());
    }

    // ---- ListBoard uses the same rule (seeded relative to the real clock, so it stays clear of the exact boundary)

    private Guid SeedTicketAgo(World world, Guid stageId, double daysAgo)
    {
        using var context = OpenTenantContext();
        var ticket = new TenantEntity.Ticket
        {
            PortalToken = Guid.NewGuid().ToString("N"), Title = "card", CandidateId = world.CandidateId, JobId = world.JobId,
            CurrentStageId = stageId, CurrentStageEnteredAt = DateTime.UtcNow.AddDays(-daysAgo),
        };
        context.Ticket.Add(ticket);
        context.SaveChanges();
        return ticket.Id;
    }

    [Fact]
    public async Task ListBoard_HidesClosedCardsPastTheSetting_AndKeepsTheRest()
    {
        SignInAsAdmin();
        SetHideClosedAfterDays(14);
        var world = SeedWorld();
        var justInside = SeedTicketAgo(world, world.HiredStageId, 13.9);
        var justOutside = SeedTicketAgo(world, world.RejectedStageId, 14.1);
        var onHold = SeedTicketAgo(world, world.OnHoldStageId, 200);
        var active = SeedTicketAgo(world, world.ActiveStageId, 200);

        var board = (await GetTicketService().ListBoard()).Items.Select(x => x.Id).ToHashSet();

        Assert.Contains(justInside, board);
        Assert.DoesNotContain(justOutside, board);
        Assert.Contains(onHold, board);
        Assert.Contains(active, board);
    }

    [Fact]
    public async Task ListBoard_WithANullSetting_ShowsEverything()
    {
        SignInAsAdmin();
        SetHideClosedAfterDays(null);
        var world = SeedWorld();
        var ancient = SeedTicketAgo(world, world.HiredStageId, 2000);

        Assert.Contains(ancient, (await GetTicketService().ListBoard()).Items.Select(x => x.Id));
    }

    [Fact]
    public async Task ListBoardAndSignals_HideTheSameTickets()
    {
        SignInAsAdmin();
        SetHideClosedAfterDays(7);
        var world = SeedWorld();
        SeedTicketAgo(world, world.HiredStageId, 3);
        SeedTicketAgo(world, world.HiredStageId, 30);
        SeedTicketAgo(world, world.RejectedStageId, 30);
        SeedTicketAgo(world, world.OnHoldStageId, 30);
        SeedTicketAgo(world, world.ActiveStageId, 30);

        var board = (await GetTicketService().ListBoard()).Items.Select(x => x.Id).OrderBy(x => x).ToList();
        // ListBoard hides against the real clock and SeedTicketAgo seeds against it, so the signals are asked for the same instant (the shared fixed Now would drift out of step as the calendar moves on).
        var signals = (await BuildService().ListSignals(DateTime.UtcNow)).Items.Select(x => x.TicketId).OrderBy(x => x).ToList();

        Assert.Equal(3, board.Count);
        Assert.Equal(board, signals);
    }

    // ---- blocked

    [Fact]
    public async Task IsBlocked_IsFalseAndReasonNull_ForATicketThatIsNotBlocked()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);

        var signals = await SignalsFor(ticket);

        Assert.False(signals.IsBlocked);
        Assert.Null(signals.BlockedReason);
    }

    [Fact]
    public async Task IsBlocked_IsTrueWithTheReason_AndTheStageTimeStateIsKept()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world, world.ActiveStageId, daysInStage: 7);
        using (var context = OpenTenantContext())
        {
            var entity = context.Ticket.Single(x => x.Id == ticket);
            entity.BlockedReason = "Waiting on the licence check";
            entity.BlockedAt = Now.AddDays(-2);
            context.SaveChanges();
        }

        var signals = await SignalsFor(ticket);

        Assert.True(signals.IsBlocked);
        Assert.Equal("Waiting on the licence check", signals.BlockedReason);
        Assert.Equal(BoardStageTimeStateConstants.Over, signals.StageTimeState);
        Assert.Equal(7, signals.DaysInStage);
    }
}
