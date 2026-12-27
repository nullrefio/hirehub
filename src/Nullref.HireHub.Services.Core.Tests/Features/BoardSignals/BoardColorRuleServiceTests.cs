using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Models;
using Nullref.HireHub.Services.Core.Features.BoardSignals.Services;
using Nullref.HireHub.Services.Core.Features.SavedView.Models;
using Nullref.HireHub.Services.Core.Features.SavedView.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.BoardSignals;

/// <summary>Chunk 52d: BoardColorRuleService (CRUD, order, cap of 10, Tenant-shared views only, palette keys) and the saved-view guards that
/// keep a rule's view shared and undeleted.</summary>
public class BoardColorRuleServiceTests : BoardSignalsTestBase
{
    private BoardColorRuleService Service() => GetService<BoardColorRuleService>();

    private Guid SharedView(string? name = null)
    {
        var world = SeedWorld(jobTitle: $"job-{Guid.NewGuid():N}");
        return SeedJobView(world.JobId, name: name);
    }

    [Fact]
    public async Task Create_AppendsRulesInOrder_AndListReturnsThemWithTheViewName()
    {
        SignInAsAdmin();
        var a = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = SharedView("Over target"), ColorKey = "violet" });
        var b = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = SharedView("Offers"), ColorKey = " Amber " });

        var list = (await Service().List()).Items;

        Assert.Equal([a.Id, b.Id], list.Select(x => x.Id));
        Assert.Equal([0, 1], list.Select(x => x.Ordinal));
        Assert.Equal(["Over target", "Offers"], list.Select(x => x.SavedViewName));
        Assert.Equal("amber", b.ColorKey); // stored in its canonical form
    }

    [Fact]
    public async Task Create_RejectsAPrivateView_AndTheRuleIsNotSaved()
    {
        var me = SignInAsAdmin();
        var world = SeedWorld();
        var mine = SeedJobView(world.JobId, SavedViewShareScopeConstants.Private, me);

        var error = await Assert.ThrowsAsync<RequestValidationException>(() => Service().Create(new SaveBoardColorRuleModel { SavedViewId = mine, ColorKey = "rose" }));

        Assert.Contains(error.Errors.SelectMany(x => x.Value), x => x.Message.Contains("shared with the whole company"));
        Assert.Empty((await Service().List()).Items);
    }

    [Fact]
    public async Task Create_TreatsSomeoneElsesPrivateViewAsNotFound()
    {
        SignInAsAdmin();
        var world = SeedWorld();
        var theirs = SeedJobView(world.JobId, SavedViewShareScopeConstants.Private, Guid.NewGuid());

        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().Create(new SaveBoardColorRuleModel { SavedViewId = theirs, ColorKey = "rose" }));
    }

    [Fact]
    public async Task Create_RejectsAnUnknownView()
        => await AssertThrowsAsyncSignedIn<KeyNotFoundException>(new SaveBoardColorRuleModel { SavedViewId = Guid.NewGuid(), ColorKey = "rose" });

    [Theory]
    [InlineData("")]
    [InlineData("magenta")]
    [InlineData("#ff0000")]
    [InlineData("red; background: url(x)")]
    public async Task Create_RejectsAColourThatIsNotOnThePalette(string key)
    {
        SignInAsAdmin();

        await Assert.ThrowsAnyAsync<Exception>(() => Service().Create(new SaveBoardColorRuleModel { SavedViewId = SharedView(), ColorKey = key }));

        Assert.Empty((await Service().List()).Items);
    }

    [Fact]
    public async Task Create_StopsAtTenRules()
    {
        SignInAsAdmin();
        for (var i = 0; i < 10; i++)
            await Service().Create(new SaveBoardColorRuleModel { SavedViewId = SharedView(), ColorKey = "blue" });

        var error = await Assert.ThrowsAsync<RequestValidationException>(() => Service().Create(new SaveBoardColorRuleModel { SavedViewId = SharedView(), ColorKey = "blue" }));

        Assert.Contains(error.Errors.SelectMany(x => x.Value), x => x.Message.Contains("10"));
        Assert.Equal(10, (await Service().List()).Items.Count);
    }

    [Fact]
    public async Task Create_AfterADelete_StillGetsAFreeOrdinal()
    {
        SignInAsAdmin();
        var first = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = SharedView(), ColorKey = "blue" });
        var second = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = SharedView(), ColorKey = "teal" });
        await Service().Delete(first.Id);

        var third = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = SharedView(), ColorKey = "rose" });

        Assert.Equal([second.Id, third.Id], (await Service().List()).Items.Select(x => x.Id));
        Assert.True(third.Ordinal > second.Ordinal);
    }

    [Fact]
    public async Task Update_ChangesTheViewAndTheColour_AndKeepsTheOrdinal()
    {
        SignInAsAdmin();
        var rule = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = SharedView(), ColorKey = "blue" });
        var newView = SharedView("Other");

        var updated = await Service().Update(rule.Id, new SaveBoardColorRuleModel { SavedViewId = newView, ColorKey = "green" });

        Assert.Equal(newView, updated.SavedViewId);
        Assert.Equal("green", updated.ColorKey);
        Assert.Equal(rule.Ordinal, updated.Ordinal);
    }

    [Fact]
    public async Task Update_RejectsAPrivateViewAndABadColour_AndAnUnknownRuleIsNotFound()
    {
        var me = SignInAsAdmin();
        var rule = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = SharedView(), ColorKey = "blue" });
        var world = SeedWorld();
        var mine = SeedJobView(world.JobId, SavedViewShareScopeConstants.Private, me);

        await Assert.ThrowsAsync<RequestValidationException>(() => Service().Update(rule.Id, new SaveBoardColorRuleModel { SavedViewId = mine, ColorKey = "blue" }));
        await Assert.ThrowsAnyAsync<Exception>(() => Service().Update(rule.Id, new SaveBoardColorRuleModel { SavedViewId = SharedView(), ColorKey = "nope" }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().Update(Guid.NewGuid(), new SaveBoardColorRuleModel { SavedViewId = SharedView(), ColorKey = "blue" }));

        var kept = Assert.Single((await Service().List()).Items);
        Assert.Equal("blue", kept.ColorKey);
    }

    [Fact]
    public async Task Delete_RemovesTheRule_AndUnknownIsNotFound()
    {
        SignInAsAdmin();
        var rule = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = SharedView(), ColorKey = "blue" });

        await Service().Delete(rule.Id);

        Assert.Empty((await Service().List()).Items);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => Service().Delete(rule.Id));
    }

    [Fact]
    public async Task Reorder_SetsTheNewOrder_AndTheSignalsFollowIt()
    {
        SignInAsAdmin();
        SetColorMode(BoardCardColorModeConstants.Rules);
        var world = SeedWorld();
        var ticket = SeedTicket(world);
        var view = SeedJobView(world.JobId);
        var a = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = view, ColorKey = "blue" });
        var b = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = view, ColorKey = "rose" });
        var c = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = view, ColorKey = "teal" });
        Assert.Equal(a.Id, (await SignalsFor(ticket)).ColorRuleId);

        var result = await Service().Reorder(new ReorderBoardColorRulesModel { RuleIds = [c.Id, a.Id, b.Id] });

        Assert.Equal([c.Id, a.Id, b.Id], result.Items.Select(x => x.Id));
        Assert.Equal([0, 1, 2], result.Items.Select(x => x.Ordinal));
        Assert.Equal(c.Id, (await SignalsFor(ticket)).ColorRuleId);
    }

    [Fact]
    public async Task Reorder_RejectsAListThatIsNotEveryRuleExactlyOnce()
    {
        SignInAsAdmin();
        var a = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = SharedView(), ColorKey = "blue" });
        var b = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = SharedView(), ColorKey = "rose" });

        await Assert.ThrowsAnyAsync<Exception>(() => Service().Reorder(new ReorderBoardColorRulesModel { RuleIds = [a.Id] }));
        await Assert.ThrowsAnyAsync<Exception>(() => Service().Reorder(new ReorderBoardColorRulesModel { RuleIds = [a.Id, a.Id] }));
        await Assert.ThrowsAnyAsync<Exception>(() => Service().Reorder(new ReorderBoardColorRulesModel { RuleIds = [a.Id, Guid.NewGuid()] }));

        Assert.Equal([a.Id, b.Id], (await Service().List()).Items.Select(x => x.Id));
    }

    [Fact]
    public async Task GetSettings_ReturnsTheCompanyModeLayoutAndRules_AndDefaultsWithoutACompanyRow()
    {
        SignInAsAdmin();
        var defaults = await Service().GetSettings();
        Assert.Equal(BoardCardColorModeConstants.StageTime, defaults.ColorMode);
        Assert.Null(defaults.Pills);
        Assert.Empty(defaults.Rules);

        using (var context = OpenTenantContext())
        {
            context.Company.Add(new TenantEntity.Company
            {
                Name = "Acme", BoardCardColorMode = BoardCardColorModeConstants.Rules,
                BoardCardPills = [BoardCardPillConstants.Offer, BoardCardPillConstants.Blocked],
            });
            context.SaveChanges();
        }

        var rule = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = SharedView("Offers"), ColorKey = "cyan" });
        var settings = await Service().GetSettings();

        Assert.Equal(BoardCardColorModeConstants.Rules, settings.ColorMode);
        Assert.Equal([BoardCardPillConstants.Offer, BoardCardPillConstants.Blocked], settings.Pills);
        var only = Assert.Single(settings.Rules);
        Assert.Equal((rule.Id, "Offers", "cyan"), (only.Id, only.SavedViewName, only.ColorKey));
    }

    // ---- the saved-view side: no cascade, and a used view stays shared

    [Fact]
    public async Task DeletingASavedViewThatARuleUses_IsA409WithAClearMessage_AndKeepsBoth()
    {
        var me = SignInAsAdmin();
        var world = SeedWorld();
        var view = SeedJobView(world.JobId, SavedViewShareScopeConstants.Tenant, me);
        await Service().Create(new SaveBoardColorRuleModel { SavedViewId = view, ColorKey = "blue" });

        var error = await Assert.ThrowsAsync<ConflictException>(() => GetService<SavedViewService>().Delete(view));

        Assert.Equal("saved_view_in_color_rule", error.Code);
        Assert.Contains("colour rule", error.Message);
        Assert.Single((await Service().List()).Items);
        using var context = OpenTenantContext();
        Assert.True(context.SavedView.Any(x => x.Id == view));
    }

    [Fact]
    public async Task AViewNoRuleUses_StillDeletes_AndAfterTheRuleGoesTheUsedViewDeletesToo()
    {
        var me = SignInAsAdmin();
        var world = SeedWorld();
        var free = SeedJobView(world.JobId, SavedViewShareScopeConstants.Tenant, me);
        var used = SeedJobView(world.JobId, SavedViewShareScopeConstants.Tenant, me);
        var rule = await Service().Create(new SaveBoardColorRuleModel { SavedViewId = used, ColorKey = "blue" });

        await GetService<SavedViewService>().Delete(free);
        await Service().Delete(rule.Id);
        await GetService<SavedViewService>().Delete(used);

        using var context = OpenTenantContext();
        Assert.False(context.SavedView.Any());
    }

    [Fact]
    public async Task MakingAUsedViewPrivate_IsA409_ButRenamingItIsFine()
    {
        var me = SignInAsAdmin();
        var world = SeedWorld();
        var view = SeedJobView(world.JobId, SavedViewShareScopeConstants.Tenant, me);
        await Service().Create(new SaveBoardColorRuleModel { SavedViewId = view, ColorKey = "blue" });
        var filter = new FilterNodeModel { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.AssignedToUserId, Operator = FilterOperatorConstants.IsNotNull };

        var error = await Assert.ThrowsAsync<ConflictException>(() => GetService<SavedViewService>().Update(view,
            new UpdateSavedViewModel { Name = "x", ShareScope = SavedViewShareScopeConstants.Private, FilterAst = filter }));
        Assert.Equal("saved_view_in_color_rule", error.Code);

        var renamed = await GetService<SavedViewService>().Update(view,
            new UpdateSavedViewModel { Name = "Renamed", ShareScope = SavedViewShareScopeConstants.Tenant, FilterAst = filter });
        Assert.Equal("Renamed", renamed.Name);
        Assert.Equal("Renamed", Assert.Single((await Service().List()).Items).SavedViewName);
    }

    private async Task AssertThrowsAsyncSignedIn<TException>(SaveBoardColorRuleModel model) where TException : Exception
    {
        SignInAsAdmin();
        await Assert.ThrowsAsync<TException>(() => Service().Create(model));
    }
}
