using MediatR;
using Moq;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 58b: <c>GET submittals</c>. The mediator is mocked: these check the route, the job-scoped ViewKanbanBoard gate and that every filter reaches the service.</summary>
public class SubmittalListControllerIT : IntegrationTestBase
{
    public SubmittalListControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private List<ListSubmittalQuery> MockList()
    {
        var sent = new List<ListSubmittalQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListSubmittalQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<PaginatedResponseModel<SubmittalListItemModel>>, CancellationToken>((query, _) => sent.Add((ListSubmittalQuery)query))
            .ReturnsAsync(new PaginatedResponseModel<SubmittalListItemModel> { Items = [], PageNumber = 1, PageSize = 10, TotalItems = 0 });
        return sent;
    }

    [Fact]
    public async Task GetList_WithViewKanbanBoard_ReturnsOk_AndPassesEveryFilterOn()
    {
        var sent = MockList();
        var clientId = Guid.NewGuid();
        var path = BaseUrl().Add(SubmittalController.ControllerMainPath);

        var response = await CreateGetRequest($"{path}?mine=true&awaiting=true&noReply=true&status=ClientReviewing&clientId={clientId}&from=2026-10-05T00:00:00Z&to=2026-10-12T00:00:00Z&search=ortiz&pageNumber=2&pageSize=25")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent).Query;
        Assert.True(query.Mine);
        Assert.True(query.Awaiting);
        Assert.True(query.NoReply);
        Assert.Equal(SubmittalStatusConstants.ClientReviewing, query.Status);
        Assert.Equal(clientId, query.ClientId);
        Assert.Equal(new DateTime(2026, 10, 5, 0, 0, 0, DateTimeKind.Utc), query.From?.ToUniversalTime());
        Assert.Equal(new DateTime(2026, 10, 12, 0, 0, 0, DateTimeKind.Utc), query.To?.ToUniversalTime());
        Assert.Equal("ortiz", query.Search);
        Assert.Equal(2, query.PageNumber);
        Assert.Equal(25, query.PageSize);
    }

    [Fact]
    public async Task GetList_WithNoFilters_LeavesThemNull()
    {
        var sent = MockList();

        var response = await CreateGetRequest(BaseUrl().Add(SubmittalController.ControllerMainPath))
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent).Query;
        Assert.Null(query.Mine);
        Assert.Null(query.Awaiting);
        Assert.Null(query.NoReply);
        Assert.Null(query.Status);
        Assert.Null(query.ClientId);
        Assert.Null(query.From);
        Assert.Null(query.To);
    }

    [Fact]
    public async Task GetList_WithoutViewKanbanBoard_ReturnsForbidden()
    {
        var response = await CreateGetRequest(BaseUrl().Add(SubmittalController.ControllerMainPath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<ListSubmittalQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetList_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(BaseUrl().Add(SubmittalController.ControllerMainPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }
}
