using Nullref.HireHub.Services.Core.Features.SavedView.Models;
using Nullref.HireHub.Services.Core.Features.SavedView.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.SavedView.Services;

/// <summary>
/// SavedViewService's ownership/visibility rules (TIER0-CHUNK5-SPEC.md §7): every user may List
/// their own Private views plus every Tenant-shared one, but only the owner may Get a Private
/// view, or Update/Delete any view at all — a caller who names someone else's Private view, or
/// anyone else's view for Update/Delete, gets the same "not found" shape as a missing row (see
/// SavedViewService's own doc comment on why that's never a 403).
/// </summary>
public class SavedViewServiceTests : TestBase
{
    private static FilterNodeModel SimpleFilter() => new()
    {
        NodeType = FilterNodeTypeConstants.Compare,
        Field = FilterFieldConstants.AssignedToUserId,
        Operator = FilterOperatorConstants.IsNotNull,
    };

    private static CreateSavedViewModel NewView(string name, SavedViewShareScopeConstants scope) => new()
    {
        Name = name,
        ShareScope = scope,
        Subject = SavedViewSubjectConstants.TicketBoard,
        FilterAst = SimpleFilter(),
    };

    [Fact]
    public async Task Create_StampsTheCallingUserAsOwner()
    {
        var ownerId = SignInAsAdmin();
        var service = GetService<SavedViewService>();

        var view = await service.Create(NewView("Mine", SavedViewShareScopeConstants.Private));

        Assert.Equal(ownerId, view.OwnerUserId);
    }

    [Fact]
    public async Task List_IncludesOwnPrivateViewsAndTenantSharedViews_ButNotSomeoneElsesPrivateView()
    {
        var ownerId = SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var mine = await service.Create(NewView("Mine", SavedViewShareScopeConstants.Private));

        // A second user owns both a Private view (must stay hidden from the first caller) and a
        // Tenant-shared one (must be visible to everyone).
        SignInAsAdmin();
        var othersShared = await service.Create(NewView("Shared", SavedViewShareScopeConstants.Tenant));
        await service.Create(NewView("Their Private", SavedViewShareScopeConstants.Private));

        SignInAs(ownerId);
        var list = (await service.List(SavedViewSubjectConstants.TicketBoard)).Items;

        // Both sides sorted: the ids are random Guids, so comparing a sorted actual against an
        // unsorted expected failed ~50% of runs (not an MSBuild race, as src/AGENTS.md once guessed).
        Assert.Equal(new[] { mine.Id, othersShared.Id }.OrderBy(x => x), list.Select(x => x.Id).OrderBy(x => x));
    }

    [Fact]
    public async Task Get_OwnPrivateView_Succeeds()
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var view = await service.Create(NewView("Mine", SavedViewShareScopeConstants.Private));

        var fetched = await service.Get(view.Id);

        Assert.Equal(view.Id, fetched.Id);
    }

    [Fact]
    public async Task Get_TenantSharedViewOwnedBySomeoneElse_Succeeds()
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var shared = await service.Create(NewView("Shared", SavedViewShareScopeConstants.Tenant));

        SignInAsAdmin();
        var fetched = await service.Get(shared.Id);

        Assert.Equal(shared.Id, fetched.Id);
    }

    [Fact]
    public async Task Get_SomeoneElsesPrivateView_ThrowsKeyNotFound()
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var theirs = await service.Create(NewView("Their Private", SavedViewShareScopeConstants.Private));

        SignInAsAdmin();
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.Get(theirs.Id));
    }

    [Fact]
    public async Task Update_Owner_PersistsTheChange()
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var view = await service.Create(NewView("Original", SavedViewShareScopeConstants.Private));

        var updated = await service.Update(view.Id, new UpdateSavedViewModel
        {
            Name = "Renamed",
            ShareScope = SavedViewShareScopeConstants.Tenant,
            FilterAst = SimpleFilter(),
        });

        Assert.Equal("Renamed", updated.Name);
        Assert.Equal(SavedViewShareScopeConstants.Tenant, updated.ShareScope);
    }

    [Fact]
    public async Task Update_NotOwner_ThrowsKeyNotFound_EvenWhenTenantShared()
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        // Tenant-shared views are visible to everyone but still only editable by their owner
        // (spec §0 Decision 7) — sharing widens read access, not write access.
        var shared = await service.Create(NewView("Shared", SavedViewShareScopeConstants.Tenant));

        SignInAsAdmin();
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.Update(shared.Id, new UpdateSavedViewModel
        {
            Name = "Hijacked",
            ShareScope = SavedViewShareScopeConstants.Tenant,
            FilterAst = SimpleFilter(),
        }));
    }

    [Fact]
    public async Task Delete_Owner_RemovesTheRow()
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var view = await service.Create(NewView("Mine", SavedViewShareScopeConstants.Private));

        await service.Delete(view.Id);

        using var context = OpenTenantContext();
        Assert.Null(context.SavedView.SingleOrDefault(x => x.Id == view.Id));
    }

    [Fact]
    public async Task Delete_NotOwner_ThrowsKeyNotFound_AndLeavesTheRowInPlace()
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var shared = await service.Create(NewView("Shared", SavedViewShareScopeConstants.Tenant));

        SignInAsAdmin();
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.Delete(shared.Id));

        using var context = OpenTenantContext();
        Assert.NotNull(context.SavedView.SingleOrDefault(x => x.Id == shared.Id));
    }
}
