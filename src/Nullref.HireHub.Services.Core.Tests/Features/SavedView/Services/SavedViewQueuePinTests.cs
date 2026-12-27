using Nullref.HireHub.Services.Core.Features.SavedView.Models;
using Nullref.HireHub.Services.Core.Features.SavedView.Services;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Services.Core.Tests.Features.SavedView.Services;

/// <summary>Chunk 60b: a saved view can be pinned into the Queues page's rail by its owner only, at most ten at a time; pinning never touches the filter or the sharing.</summary>
public class SavedViewQueuePinTests : TestBase
{
    private static CreateSavedViewModel NewView(string name = "Hot ICU", SavedViewShareScopeConstants scope = SavedViewShareScopeConstants.Private) => new()
    {
        Name = name,
        ShareScope = scope,
        Subject = SavedViewSubjectConstants.TicketBoard,
        FilterAst = new FilterNodeModel { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.AssignedToUserId, Operator = FilterOperatorConstants.IsNotNull },
    };

    [Fact]
    public async Task ANewView_IsNotPinned_AndThePinRoundTrips()
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var view = await service.Create(NewView(scope: SavedViewShareScopeConstants.Tenant));
        Assert.False(view.QueuePinned);

        var pinned = await service.SaveQueuePin(view.Id, new SaveSavedViewQueuePinModel { Pinned = true });

        Assert.True(pinned.QueuePinned);
        Assert.True((await service.Get(view.Id)).QueuePinned);
        Assert.Equal(SavedViewShareScopeConstants.Tenant, pinned.ShareScope);
        Assert.Equal("Hot ICU", pinned.Name);

        var unpinned = await service.SaveQueuePin(view.Id, new SaveSavedViewQueuePinModel { Pinned = false });
        Assert.False(unpinned.QueuePinned);
    }

    [Fact]
    public async Task OnlyTheOwnerCanPin_ASharedViewOfSomeoneElse_IsNotFound()
    {
        var owner = SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var view = await service.Create(NewView(scope: SavedViewShareScopeConstants.Tenant));

        SignInAsUserWithPermissions(PermissionConstants.ViewKanbanBoard);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.SaveQueuePin(view.Id, new SaveSavedViewQueuePinModel { Pinned = true }));

        SignInAs(owner);
        Assert.False((await service.Get(view.Id)).QueuePinned);
    }

    [Fact]
    public async Task AtMostTenViewsCanBePinned_ButARepeatedPinOfAPinnedViewIsFine()
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var views = new List<SavedViewModel>();
        for (var i = 0; i < SavedViewService.MaxPinnedQueues + 1; i++)
            views.Add(await service.Create(NewView($"View {i}")));
        foreach (var view in views.Take(SavedViewService.MaxPinnedQueues))
            await service.SaveQueuePin(view.Id, new SaveSavedViewQueuePinModel { Pinned = true });

        var error = await Assert.ThrowsAsync<CodedUnprocessableException>(() => service.SaveQueuePin(views[^1].Id, new SaveSavedViewQueuePinModel { Pinned = true }));
        Assert.Equal("queue_pin_limit", error.Code);

        await service.SaveQueuePin(views[0].Id, new SaveSavedViewQueuePinModel { Pinned = true });
        await service.SaveQueuePin(views[0].Id, new SaveSavedViewQueuePinModel { Pinned = false });
        Assert.True((await service.SaveQueuePin(views[^1].Id, new SaveSavedViewQueuePinModel { Pinned = true })).QueuePinned);
    }
}
