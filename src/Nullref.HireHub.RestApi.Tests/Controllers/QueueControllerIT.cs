using MediatR;
using Moq;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Queue.Models;
using Nullref.HireHub.Services.Core.Features.Queue.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 60b: <c>GET queues/counts</c>, <c>GET queues/{kind}</c> and <c>GET queues/views/{id}</c>. The mediator is mocked: these check the routes, the job-scoped ViewKanbanBoard gate and that every parameter reaches the service.</summary>
public class QueueControllerIT : IntegrationTestBase
{
    public QueueControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static PaginatedResponseModel<QueueItemModel> EmptyPage() => new() { Items = [], PageNumber = 1, PageSize = 25, TotalItems = 0 };

    private string Path(string tail) => $"{BaseUrl().Add(QueueController.ControllerMainPath)}/{tail}";

    [Fact]
    public async Task GetCounts_WithViewKanbanBoard_ReturnsOk_AndPassesMineAndClientOn()
    {
        GetCountsQueueQuery? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<GetCountsQueueQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<QueueCountsModel>, CancellationToken>((query, _) => sent = (GetCountsQueueQuery)query)
            .ReturnsAsync(new QueueCountsModel { GeneratedAt = DateTime.UtcNow });
        var clientId = Guid.NewGuid();

        var response = await CreateGetRequest($"{Path(QueueController.CountsPath)}?mine=true&clientId={clientId}")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.NotNull(sent);
        Assert.True(sent!.Mine);
        Assert.Equal(clientId, sent.ClientId);
    }

    [Fact]
    public async Task GetCounts_WithNoParameters_MeansTheWholeBoard()
    {
        GetCountsQueueQuery? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<GetCountsQueueQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<QueueCountsModel>, CancellationToken>((query, _) => sent = (GetCountsQueueQuery)query)
            .ReturnsAsync(new QueueCountsModel { GeneratedAt = DateTime.UtcNow });

        var response = await CreateGetRequest(Path(QueueController.CountsPath)).WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client);

        await AssertOkResponse(response);
        Assert.False(sent!.Mine);
        Assert.Null(sent.ClientId);
    }

    [Fact]
    public async Task GetList_ByKindName_PassesTheKindAndEveryFilterOn()
    {
        ListQueueQuery? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<ListQueueQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<PaginatedResponseModel<QueueItemModel>>, CancellationToken>((query, _) => sent = (ListQueueQuery)query)
            .ReturnsAsync(EmptyPage());
        var clientId = Guid.NewGuid();

        var response = await CreateGetRequest($"{Path("FeedbackOwed")}?mine=true&clientId={clientId}&pageNumber=2&pageSize=50")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.NotNull(sent);
        Assert.Equal(QueueKindConstants.FeedbackOwed, sent!.Kind);
        Assert.True(sent.Query.Mine);
        Assert.Equal(clientId, sent.Query.ClientId);
        Assert.Equal(2, sent.Query.PageNumber);
        Assert.Equal(50, sent.Query.PageSize);
    }

    [Fact]
    public async Task GetList_EveryKindNameIsARoute()
    {
        _mediator.Setup(x => x.Send(It.IsAny<ListQueueQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(EmptyPage());

        foreach (var kind in Enum.GetValues<QueueKindConstants>())
        {
            var response = await CreateGetRequest(Path(kind.ToString())).WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client);
            await AssertOkResponse(response);
        }
    }

    [Fact]
    public async Task GetList_AnUnknownKind_IsNotOk()
    {
        var response = await CreateGetRequest(Path("Nonsense")).WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client);

        Assert.False(response.IsSuccessStatusCode);
    }

    [Fact]
    public async Task GetList_ForAQueueTheCallerMayNotWork_IsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<ListQueueQuery>(), It.IsAny<CancellationToken>())).ThrowsAsync(new KeyNotFoundException("queue not found"));

        var response = await CreateGetRequest(Path("EndingSoon")).WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task GetSavedView_PassesTheIdOn_AndAnotherUsersViewIsNotFound()
    {
        var id = Guid.NewGuid();
        ListSavedViewQueueQuery? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<ListSavedViewQueueQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<PaginatedResponseModel<QueueItemModel>>, CancellationToken>((query, _) => sent = (ListSavedViewQueueQuery)query)
            .ReturnsAsync(EmptyPage());

        var ok = await CreateGetRequest($"{Path(QueueController.ViewsPath)}/{id}?pageSize=10").WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client);

        await AssertOkResponse(ok);
        Assert.Equal(id, sent!.SavedViewId);
        Assert.Equal(10, sent.Query.PageSize);

        _mediator.Setup(x => x.Send(It.IsAny<ListSavedViewQueueQuery>(), It.IsAny<CancellationToken>())).ThrowsAsync(new KeyNotFoundException("not found"));
        var missing = await CreateGetRequest($"{Path(QueueController.ViewsPath)}/{Guid.NewGuid()}").WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client);
        await AssertNotFoundResponse(missing);
    }

    [Theory]
    [InlineData("counts")]
    [InlineData("PastTarget")]
    public async Task Reading_WithoutViewKanbanBoard_ReturnsForbidden(string tail)
    {
        var response = await CreateGetRequest(Path(tail)).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<GetCountsQueueQuery>(), It.IsAny<CancellationToken>()), Times.Never);
        _mediator.Verify(x => x.Send(It.IsAny<ListQueueQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Reading_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(Path(QueueController.CountsPath)).WithInvalidAuthorizationHeader().SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetList_ClearToStart_IsARouteAndTheKindReachesTheService()
    {
        ListQueueQuery? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<ListQueueQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<PaginatedResponseModel<QueueItemModel>>, CancellationToken>((query, _) => sent = (ListQueueQuery)query)
            .ReturnsAsync(EmptyPage());

        await AssertOkResponse(await CreateGetRequest(Path("ClearToStart")).WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));

        Assert.Equal(QueueKindConstants.ClearToStart, sent!.Kind);
        Assert.Equal(7, (int)QueueKindConstants.ClearToStart);
    }
}
