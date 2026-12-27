using Nullref.HireHub.Services.Models;
using Nullref.HireHub.Services.Core.Features.SavedView.Models;
using Nullref.HireHub.Services.Core.Features.SavedView.Services;
using Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.SavedView.Services;

/// <summary>
/// Chunk 59a: the pipeline grid's column chooser and sort are stored on the saved view by its owner (<c>SaveGridState</c>). Only the owner may store them (anyone else's view, shared or not, is a 404), only known columns are accepted,
/// Candidate stays first, an empty list resets to the defaults, and the view's filter and sharing are never touched.
/// </summary>
public class SavedViewGridStateTests : TestBase
{
    private static CreateSavedViewModel NewView(SavedViewShareScopeConstants scope = SavedViewShareScopeConstants.Private) => new()
    {
        Name = "My view",
        ShareScope = scope,
        Subject = SavedViewSubjectConstants.TicketBoard,
        FilterAst = new FilterNodeModel { NodeType = FilterNodeTypeConstants.Compare, Field = FilterFieldConstants.AssignedToUserId, Operator = FilterOperatorConstants.IsNotNull },
    };

    [Fact]
    public async Task ANewView_HasNoStoredGridState()
    {
        SignInAsAdmin();

        var view = await GetService<SavedViewService>().Create(NewView());

        Assert.Null(view.GridColumns);
        Assert.Null(view.GridSort);
    }

    [Fact]
    public async Task TheOwner_StoresColumnsAndSort_AndReadsThemBack()
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var view = await service.Create(NewView(SavedViewShareScopeConstants.Tenant));
        var field = Guid.NewGuid();

        var saved = await service.SaveGridState(view.Id, new SaveSavedViewGridStateModel
        {
            Columns = ["job", "stage", $"cf:{field}", "readiness"],
            Sort = "lastActivity:desc",
        });

        Assert.Equal(["candidate", "job", "stage", $"cf:{field}", "readiness"], saved.GridColumns);
        Assert.Equal("lastActivity:desc", saved.GridSort);
        var read = await service.Get(view.Id);
        Assert.Equal(saved.GridColumns, read.GridColumns);
        Assert.Equal("lastActivity:desc", read.GridSort);
        Assert.Equal(SavedViewShareScopeConstants.Tenant, read.ShareScope);
        Assert.Equal("My view", read.Name);
    }

    [Fact]
    public async Task AnEmptyColumnList_AndNoSort_ResetToTheDefaults()
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var view = await service.Create(NewView());
        await service.SaveGridState(view.Id, new SaveSavedViewGridStateModel { Columns = ["candidate", "stage"], Sort = "stage" });

        var reset = await service.SaveGridState(view.Id, new SaveSavedViewGridStateModel { Columns = [] });

        Assert.Null(reset.GridColumns);
        Assert.Null(reset.GridSort);
    }

    [Fact]
    public async Task RepeatedColumns_AreDroppedAndTheSortIsCanonical()
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var view = await service.Create(NewView());

        var saved = await service.SaveGridState(view.Id, new SaveSavedViewGridStateModel { Columns = ["stage", "stage", " job "], Sort = "Stage:DESC" });

        Assert.Equal(["candidate", "stage", "job"], saved.GridColumns);
        Assert.Equal("stage:desc", saved.GridSort);
    }

    [Theory]
    [InlineData("password")]
    [InlineData("cf:not-a-guid")]
    [InlineData("")]
    public async Task AnUnknownColumn_IsRefused_AndNothingIsStored(string column)
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var view = await service.Create(NewView());

        var error = await Assert.ThrowsAsync<CodedUnprocessableException>(() => service.SaveGridState(view.Id, new SaveSavedViewGridStateModel { Columns = ["job", column] }));

        Assert.Equal("grid_columns_invalid", error.Code);
        Assert.Null((await service.Get(view.Id)).GridColumns);
    }

    [Theory]
    [InlineData("readiness")]
    [InlineData("stage:sideways")]
    [InlineData("nonsense")]
    public async Task AnUnsortableOrUnknownSort_IsRefused(string sort)
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var view = await service.Create(NewView());

        var error = await Assert.ThrowsAsync<CodedUnprocessableException>(() => service.SaveGridState(view.Id, new SaveSavedViewGridStateModel { Sort = sort }));

        Assert.Equal("grid_sort_invalid", error.Code);
    }

    [Fact]
    public async Task TooManyColumns_AreRefused()
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var view = await service.Create(NewView());
        var many = Enumerable.Range(0, TicketGridColumns.MaxColumns + 1).Select(_ => $"cf:{Guid.NewGuid()}").ToList();

        await Assert.ThrowsAsync<CodedUnprocessableException>(() => service.SaveGridState(view.Id, new SaveSavedViewGridStateModel { Columns = many }));
    }

    [Fact]
    public async Task SomeoneElsesView_SharedOrPrivate_IsNotFound()
    {
        var ownerId = SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var shared = await service.Create(NewView(SavedViewShareScopeConstants.Tenant));
        var priv = await service.Create(NewView());

        SignInAsAdmin();
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.SaveGridState(shared.Id, new SaveSavedViewGridStateModel { Columns = ["job"] }));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.SaveGridState(priv.Id, new SaveSavedViewGridStateModel { Columns = ["job"] }));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.SaveGridState(Guid.NewGuid(), new SaveSavedViewGridStateModel { Columns = ["job"] }));

        SignInAs(ownerId);
        Assert.Null((await service.Get(shared.Id)).GridColumns);
    }

    [Fact]
    public async Task UpdatingTheViewLater_KeepsTheStoredGridState()
    {
        SignInAsAdmin();
        var service = GetService<SavedViewService>();
        var view = await service.Create(NewView());
        await service.SaveGridState(view.Id, new SaveSavedViewGridStateModel { Columns = ["job", "stage"], Sort = "job" });

        var updated = await service.Update(view.Id, new UpdateSavedViewModel { Name = "Renamed", ShareScope = SavedViewShareScopeConstants.Private, FilterAst = view.FilterAst });

        Assert.Equal("Renamed", updated.Name);
        Assert.Equal(["candidate", "job", "stage"], updated.GridColumns);
        Assert.Equal("job", updated.GridSort);
    }
}
