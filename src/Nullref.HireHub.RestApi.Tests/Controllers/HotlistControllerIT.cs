using System.Net;
using MediatR;
using Moq;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Export.Models;
using Nullref.HireHub.Services.Core.Features.Export.Queries;
using Nullref.HireHub.Services.Core.Features.Hotlist.Commands;
using Nullref.HireHub.Services.Core.Features.Hotlist.Models;
using Nullref.HireHub.Services.Core.Features.Hotlist.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// Chunk 59b: the hotlist routes. The mediator is mocked: these check the routes, the commands and queries each one sends with its body, the gates (any signed-in user for the list and its owner-checked writes, EditCandidates
/// for the email), the coded errors and the CSV download. Ownership and visibility are the service's and are covered in Services.Core.Tests.
/// </summary>
public class HotlistControllerIT : IntegrationTestBase
{
    public HotlistControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(HotlistController.ControllerMainPath);

    private static HotlistModel Hotlist(Guid? id = null) => new() { Id = id ?? Guid.NewGuid(), Name = "Hot ICU RNs", OwnerUserId = Guid.NewGuid(), ShareScope = SavedViewShareScopeConstants.Tenant, ModifiedTimestamp = DateTime.UtcNow };

    [Fact]
    public async Task List_AnySignedInUser_IsOk_AndUnauthenticatedIsUnauthorized()
    {
        _mediator.Setup(x => x.Send(It.IsAny<ListHotlistQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ListItemsModel<HotlistModel> { Items = [Hotlist()] });

        await AssertOkResponse(await CreateGetRequest(DomainPath).WithPermission().SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(DomainPath).WithInvalidAuthorizationHeader().SendAsync(_client));
    }

    [Fact]
    public async Task Get_SendsTheIdOn_AndASomeoneElsesPrivateListIsNotFound()
    {
        var id = Guid.NewGuid();
        GetHotlistQuery? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<GetHotlistQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<HotlistModel>, CancellationToken>((query, _) => sent = (GetHotlistQuery)query)
            .ReturnsAsync(Hotlist(id));

        await AssertOkResponse(await CreateGetRequest($"{DomainPath}/{id}").WithPermission().SendAsync(_client));
        Assert.Equal(id, sent!.Id);

        _mediator.Setup(x => x.Send(It.IsAny<GetHotlistQuery>(), It.IsAny<CancellationToken>())).ThrowsAsync(new KeyNotFoundException("Hotlist not found."));
        await AssertNotFoundResponse(await CreateGetRequest($"{DomainPath}/{Guid.NewGuid()}").WithPermission().SendAsync(_client));
    }

    [Fact]
    public async Task GetItems_PassesTheKindSearchAndPagingOn()
    {
        var id = Guid.NewGuid();
        ListItemsHotlistQuery? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<ListItemsHotlistQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<PaginatedResponseModel<HotlistItemModel>>, CancellationToken>((query, _) => sent = (ListItemsHotlistQuery)query)
            .ReturnsAsync(new PaginatedResponseModel<HotlistItemModel> { Items = [] });

        var response = await CreateGetRequest($"{DomainPath}/{id}/{HotlistController.ItemsPath}?Kind=Candidate&Search=ann&PageNumber=2&PageSize=25").WithPermission().SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(id, sent!.Id);
        Assert.Equal(HotlistItemKindConstants.Candidate, sent.Query.Kind);
        Assert.Equal("ann", sent.Query.Search);
        Assert.Equal((2, 25), (sent.Query.PageNumber, sent.Query.PageSize));
    }

    [Fact]
    public async Task Create_SendsTheBody_AndANameClashIsAConflict()
    {
        CreateHotlistCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<CreateHotlistCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<HotlistModel>, CancellationToken>((command, _) => sent = (CreateHotlistCommand)command)
            .ReturnsAsync(Hotlist());

        var response = await CreatePostRequest(DomainPath, new SaveHotlistModel { Name = "Hot ICU RNs", ShareScope = SavedViewShareScopeConstants.Tenant, Description = "Nov" }).WithPermission().SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(("Hot ICU RNs", SavedViewShareScopeConstants.Tenant, "Nov"), (sent!.Model.Name, sent.Model.ShareScope, sent.Model.Description));

        _mediator.Setup(x => x.Send(It.IsAny<CreateHotlistCommand>(), It.IsAny<CancellationToken>())).ThrowsAsync(new Nullref.HireHub.Services.Models.ConflictException("hotlist_name_taken", "You already have a hotlist called Hot ICU RNs."));
        var clash = await CreatePostRequest(DomainPath, new SaveHotlistModel { Name = "Hot ICU RNs" }).WithPermission().SendAsync(_client);
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
        Assert.Contains("hotlist_name_taken", await clash.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Update_AndDelete_SendTheIdAndAreOwnerChecked_InTheService()
    {
        var id = Guid.NewGuid();
        UpdateHotlistCommand? updated = null;
        DeleteHotlistCommand? deleted = null;
        _mediator.Setup(x => x.Send(It.IsAny<UpdateHotlistCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<HotlistModel>, CancellationToken>((command, _) => updated = (UpdateHotlistCommand)command)
            .ReturnsAsync(Hotlist(id));
        _mediator.Setup(x => x.Send(It.IsAny<DeleteHotlistCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Unit>, CancellationToken>((command, _) => deleted = (DeleteHotlistCommand)command)
            .ReturnsAsync(Unit.Value);

        await AssertOkResponse(await CreatePutRequest($"{DomainPath}/{id}", new SaveHotlistModel { Name = "Renamed" }).WithPermission().SendAsync(_client));
        await AssertNoContentResponse(await CreateDeleteRequest($"{DomainPath}/{id}").WithPermission().SendAsync(_client));

        Assert.Equal((id, "Renamed"), (updated!.Id, updated.Model.Name));
        Assert.Equal(id, deleted!.Id);

        _mediator.Setup(x => x.Send(It.IsAny<DeleteHotlistCommand>(), It.IsAny<CancellationToken>())).ThrowsAsync(new KeyNotFoundException("Hotlist not found."));
        await AssertNotFoundResponse(await CreateDeleteRequest($"{DomainPath}/{Guid.NewGuid()}").WithPermission().SendAsync(_client));
    }

    [Fact]
    public async Task BulkAddRemoveAndReorder_SendTheirBodies_ToTheirCommands()
    {
        var id = Guid.NewGuid();
        var candidate = Guid.NewGuid();
        var ticket = Guid.NewGuid();
        var item = Guid.NewGuid();
        AddItemsHotlistCommand? add = null;
        RemoveItemsHotlistCommand? remove = null;
        MoveItemsHotlistCommand? move = null;
        _mediator.Setup(x => x.Send(It.IsAny<AddItemsHotlistCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<HotlistBulkResultModel>, CancellationToken>((command, _) => add = (AddItemsHotlistCommand)command)
            .ReturnsAsync(new HotlistBulkResultModel());
        _mediator.Setup(x => x.Send(It.IsAny<RemoveItemsHotlistCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<HotlistBulkResultModel>, CancellationToken>((command, _) => remove = (RemoveItemsHotlistCommand)command)
            .ReturnsAsync(new HotlistBulkResultModel());
        _mediator.Setup(x => x.Send(It.IsAny<MoveItemsHotlistCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Unit>, CancellationToken>((command, _) => move = (MoveItemsHotlistCommand)command)
            .ReturnsAsync(Unit.Value);

        await AssertOkResponse(await CreatePostRequest($"{DomainPath}/{id}/{HotlistController.ItemsPath}", new AddHotlistItemsModel { CandidateIds = [candidate], TicketIds = [ticket] }).WithPermission().SendAsync(_client));
        await AssertOkResponse(await CreatePostRequest($"{DomainPath}/{id}/{HotlistController.ItemsPath}/{HotlistController.RemovePath}", new RemoveHotlistItemsModel { ItemIds = [item] }).WithPermission().SendAsync(_client));
        await AssertNoContentResponse(await CreatePutRequest($"{DomainPath}/{id}/{HotlistController.ItemsPath}/{HotlistController.OrderPath}", new MoveHotlistItemsModel { ItemIds = [item], Direction = HotlistMoveDirectionConstants.Top }).WithPermission().SendAsync(_client));

        Assert.Equal([candidate], add!.Model.CandidateIds);
        Assert.Equal([ticket], add.Model.TicketIds);
        Assert.Equal([item], remove!.Model.ItemIds);
        Assert.Equal((id, HotlistMoveDirectionConstants.Top), (move!.Id, move.Model.Direction));
    }

    [Fact]
    public async Task BulkAdd_AnOversizedBatch_IsABadRequest_BeforeTheService()
    {
        var response = await CreatePostRequest($"{DomainPath}/{Guid.NewGuid()}/{HotlistController.ItemsPath}", new AddHotlistItemsModel { CandidateIds = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList() }).WithPermission().SendAsync(_client);

        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity);
        _mediator.Verify(x => x.Send(It.IsAny<AddItemsHotlistCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Email_NeedsEditCandidates_AndSendsTheItemsAndTemplate()
    {
        var id = Guid.NewGuid();
        var template = Guid.NewGuid();
        var item = Guid.NewGuid();
        EmailItemsHotlistCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<EmailItemsHotlistCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<HotlistBulkResultModel>, CancellationToken>((command, _) => sent = (EmailItemsHotlistCommand)command)
            .ReturnsAsync(new HotlistBulkResultModel());
        var url = $"{DomainPath}/{id}/{HotlistController.EmailPath}";
        var body = new EmailHotlistModel { ItemIds = [item], EmailTemplateId = template };

        await AssertForbiddenResponse(await CreatePostRequest(url, body).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreatePostRequest(url, body).WithInvalidAuthorizationHeader().SendAsync(_client));
        Assert.Null(sent);

        await AssertOkResponse(await CreatePostRequest(url, body).WithPermission(PermissionConstants.EditCandidates).SendAsync(_client));
        Assert.Equal(id, sent!.Id);
        Assert.Equal([item], sent.Model.ItemIds);
        Assert.Equal(template, sent.Model.EmailTemplateId);
    }

    [Fact]
    public async Task Export_IsACsvDownload_ForAnySignedInUser()
    {
        var id = Guid.NewGuid();
        GetHotlistExportQuery? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<GetHotlistExportQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<CsvFileModel>, CancellationToken>((query, _) => sent = (GetHotlistExportQuery)query)
            .ReturnsAsync(new CsvFileModel { Content = [0xEF, 0xBB, 0xBF, .. "A\r\n1\r\n"u8.ToArray()], FileName = "hotlist-hot-icu-rns-2026-10-09.csv", RowCount = 1 });

        var response = await CreateGetRequest($"{DomainPath}/{id}/{HotlistController.ExportPath}").WithPermission().SendAsync(_client);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("hotlist-hot-icu-rns-2026-10-09.csv", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(id, sent!.Id);
        await AssertUnauthorizedResponse(await CreateGetRequest($"{DomainPath}/{id}/{HotlistController.ExportPath}").WithInvalidAuthorizationHeader().SendAsync(_client));
    }
}
