namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>
/// Chunk 52d: colour rules in the signals query. In Rules mode each rule's saved-view filter runs against the visible tickets, the first
/// rule by Ordinal that matches a ticket wins (<c>ColorRuleId</c>), and a ticket that matches none gets null (the card stays neutral). Outside
/// Rules mode nothing is evaluated; a viewer's own mode overrides the company's.
/// </summary>
public class BoardColorRuleSignalsTests : BoardSignalsTestBase
{
    [Fact]
    public async Task RulesMode_FirstMatchByOrdinalWins_NotByCreationOrder()
    {
        SignInAsAdmin();
        SetColorMode(BoardCardColorModeConstants.Rules);
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        var view = SeedJobView(world.JobId);
        var second = SeedColorRule(view, "cyan", 5);
        var first = SeedColorRule(view, "violet", 2); // created later, lower ordinal

        var signals = await SignalsFor(ticket);

        Assert.Equal(first, signals.ColorRuleId);
        Assert.NotEqual(second, signals.ColorRuleId);
    }

    [Fact]
    public async Task RulesMode_EachTicketGetsTheFirstRuleThatMatchesIt_AndNonMatchingTicketsGetNone()
    {
        SignInAsAdmin();
        SetColorMode(BoardCardColorModeConstants.Rules);
        var world = SeedWorld();
        var jobB = SeedJob(world, title: "Job B");
        var jobC = SeedJob(world, title: "Job C");
        var onA = SeedTicket(world);
        var onB = SeedTicket(world, jobId: jobB);
        var onC = SeedTicket(world, jobId: jobC);
        var ruleA = SeedColorRule(SeedJobView(world.JobId), "violet", 0);
        var ruleB = SeedColorRule(SeedJobView(jobB), "amber", 1);

        var items = (await BuildService().ListSignals(Now)).Items;

        Assert.Equal(ruleA, items.Single(x => x.TicketId == onA).ColorRuleId);
        Assert.Equal(ruleB, items.Single(x => x.TicketId == onB).ColorRuleId);
        Assert.Null(items.Single(x => x.TicketId == onC).ColorRuleId);
    }

    [Fact]
    public async Task NotRulesMode_NoRuleIsEvaluated_EvenWhenRulesExist()
    {
        SignInAsAdmin();
        SetColorMode(BoardCardColorModeConstants.StageTime);
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        SeedColorRule(SeedJobView(world.JobId), "violet", 0);

        Assert.Null((await SignalsFor(ticket)).ColorRuleId);
    }

    [Fact]
    public async Task TheViewersOwnModeOverridesTheCompanys_InBothDirections()
    {
        SignInAsAdmin();
        SetColorMode(BoardCardColorModeConstants.StageTime);
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        var rule = SeedColorRule(SeedJobView(world.JobId), "violet", 0);

        var picksRules = (await BuildService().ListSignals(Now, BoardCardColorModeConstants.Rules)).Items.Single(x => x.TicketId == ticket);
        Assert.Equal(rule, picksRules.ColorRuleId);

        SetColorMode(BoardCardColorModeConstants.Rules);
        var picksSource = (await BuildService().ListSignals(Now, BoardCardColorModeConstants.Source)).Items.Single(x => x.TicketId == ticket);
        Assert.Null(picksSource.ColorRuleId);
    }

    [Fact]
    public async Task ARuleWhoseViewIsNoLongerShared_IsSkipped_SoAPrivateViewCanNeverColourABoard()
    {
        SignInAsAdmin();
        SetColorMode(BoardCardColorModeConstants.Rules);
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        var privateView = SeedJobView(world.JobId, SavedViewShareScopeConstants.Private);
        SeedColorRule(privateView, "violet", 0); // only reachable by writing the table directly: the service refuses it

        Assert.Null((await SignalsFor(ticket)).ColorRuleId);
    }

    [Fact]
    public async Task ARuleNeverColoursACardTheViewerCannotSee()
    {
        var world = SeedWorld(confidentialJob: true);
        SeedTicket(world);
        SetColorMode(BoardCardColorModeConstants.Rules);
        SeedColorRule(SeedJobView(world.JobId), "violet", 0);
        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);

        Assert.Empty((await BuildService().ListSignals(Now)).Items);
    }

    [Fact]
    public async Task TheJobsColourKeyIsCarriedOnTheSignals()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        using (var context = OpenTenantContext())
        {
            context.Job.Single(x => x.Id == world.JobId).Color = "rose";
            context.SaveChanges();
        }

        Assert.Equal("rose", (await SignalsFor(ticket)).JobColor);
    }
}
