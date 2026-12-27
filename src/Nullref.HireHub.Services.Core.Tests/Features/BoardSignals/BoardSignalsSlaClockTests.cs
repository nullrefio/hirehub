namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>
/// Chunk 60a -- the SLA clock on the board's card signals. The stage clock is due CurrentStageEnteredAt + TargetDays (the world's Active stage has a 4-day target); a stage without a target, an OnHold stage and the closed stages have no clock.
/// The submittal clock is due SubmittedAt + Company.SubmittalFeedbackHours while the client has not answered. The fixed clock is <see cref="BoardSignalsTestBase.Now"/>.
/// </summary>
public class BoardSignalsSlaClockTests : BoardSignalsTestBase
{
    private void SetFeedbackHours(int hours)
    {
        using var context = OpenTenantContext();
        var company = context.Company.FirstOrDefault();
        if (company == null)
        {
            company = new TenantEntity.Company { Name = "Acme" };
            context.Company.Add(company);
        }

        company.SubmittalFeedbackHours = hours;
        context.SaveChanges();
    }

    private void SeedSubmittal(Guid ticketId, double hoursAgo, SubmittalStatusConstants status)
    {
        using var context = OpenTenantContext();
        context.Submittal.Add(new TenantEntity.Submittal { TicketId = ticketId, SubmittedAt = Now.AddHours(-hoursAgo), SubmittedByUserId = Guid.NewGuid(), Status = status });
        context.SaveChanges();
    }

    [Theory]
    [InlineData(0.0, 4 * 24.0, BoardDueStateConstants.OnTrack)]       // just entered: due in 4 days
    [InlineData(3.0, 24.0, BoardDueStateConstants.OnTrack)]           // exactly 24 hours left
    [InlineData(3.01, 23.76, BoardDueStateConstants.DueSoon)]         // a little under 24 hours left
    [InlineData(3.9, 2.4, BoardDueStateConstants.DueSoon)]
    [InlineData(4.0, 0.0, BoardDueStateConstants.DueSoon)]            // exactly the due moment
    [InlineData(4.01, -0.24, BoardDueStateConstants.Late)]
    [InlineData(6.0, -48.0, BoardDueStateConstants.Late)]
    public async Task ActiveStageWithATarget_HasADueTimeAndState(double daysInStage, double hoursLeft, BoardDueStateConstants expected)
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world, daysInStage: daysInStage);

        var signals = await SignalsFor(ticket);

        Assert.Equal(Now.AddHours(hoursLeft), signals.DueAt!.Value, TimeSpan.FromSeconds(1));
        Assert.Equal(expected, signals.DueState);
    }

    [Fact]
    public async Task StageWithoutATarget_OnHold_AndClosedStages_HaveNoClock()
    {
        SignInAsAdmin();
        SetHideClosedAfterDays(null);
        var world = SeedWorld();
        var noTarget = SeedTicket(world, world.NoTargetStageId, daysInStage: 30);
        var onHold = SeedTicket(world, world.OnHoldStageId, daysInStage: 30);
        var hired = SeedTicket(world, world.HiredStageId, daysInStage: 30);
        var rejected = SeedTicket(world, world.RejectedStageId, daysInStage: 30);

        foreach (var id in new[] { noTarget, onHold, hired, rejected })
        {
            var signals = await SignalsFor(id);
            Assert.Null(signals.DueAt);
            Assert.Null(signals.DueState);
        }
    }

    [Fact]
    public async Task ABlockedTicket_KeepsItsClock()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world, daysInStage: 5);
        using (var context = OpenTenantContext())
        {
            var entity = context.Ticket.Single(x => x.Id == ticket);
            entity.BlockedReason = "Waiting on the facility";
            context.SaveChanges();
        }

        Assert.Equal(BoardDueStateConstants.Late, (await SignalsFor(ticket)).DueState);
    }

    [Theory]
    [InlineData(30.0, 48, BoardDueStateConstants.DueSoon)]    // 18 hours left
    [InlineData(10.0, 48, BoardDueStateConstants.OnTrack)]    // 38 hours left
    [InlineData(24.0, 48, BoardDueStateConstants.OnTrack)]    // exactly 24 hours left
    [InlineData(24.5, 48, BoardDueStateConstants.DueSoon)]
    [InlineData(48.0, 48, BoardDueStateConstants.DueSoon)]    // exactly due
    [InlineData(48.5, 48, BoardDueStateConstants.Late)]
    [InlineData(20.0, 12, BoardDueStateConstants.Late)]       // a shorter company window
    public async Task AWaitingSubmittal_DueAtIsSentPlusTheCompanyFeedbackHours(double hoursAgo, int windowHours, BoardDueStateConstants expected)
    {
        SignInAsAdmin();
        SetFeedbackHours(windowHours);
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        SeedSubmittal(ticket, hoursAgo, SubmittalStatusConstants.Sent);

        var submittal = (await SignalsFor(ticket)).LatestSubmittal!;

        Assert.Equal(Now.AddHours(-hoursAgo + windowHours), submittal.DueAt!.Value, TimeSpan.FromSeconds(1));
        Assert.Equal(expected, submittal.DueState);
    }

    [Fact]
    public async Task SubmittalWithoutACompanyRow_UsesTheFortyEightHourDefault()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        SeedSubmittal(ticket, 10, SubmittalStatusConstants.ClientReviewing);

        Assert.Equal(Now.AddHours(38), (await SignalsFor(ticket)).LatestSubmittal!.DueAt!.Value, TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData(SubmittalStatusConstants.InterviewRequested)]
    [InlineData(SubmittalStatusConstants.Accepted)]
    [InlineData(SubmittalStatusConstants.Declined)]
    [InlineData(SubmittalStatusConstants.Withdrawn)]
    public async Task ASubmittalThatIsNotWaiting_HasNoClock(SubmittalStatusConstants status)
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        SeedSubmittal(ticket, 300, status);

        var submittal = (await SignalsFor(ticket)).LatestSubmittal!;

        Assert.Null(submittal.DueAt);
        Assert.Null(submittal.DueState);
    }
}
