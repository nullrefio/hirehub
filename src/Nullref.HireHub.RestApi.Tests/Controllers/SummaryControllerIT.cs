using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Queries;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Summary.Models;
using Nullref.HireHub.Services.Core.Features.Summary.Queries;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 57b: <c>GET clients/{id}/summary</c> (any signed-in staff user), <c>GET jobs/{id}/summary</c> (ViewKanbanBoard) and the <c>clientId</c> / <c>facilityId</c> the board and the assignment pages take. The mediator is mocked: these check
/// routes, permission attributes, model binding and that the ids reach the service.</summary>
public class SummaryControllerIT : IntegrationTestBase
{
    public SummaryControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    [Fact]
    public async Task GetClientSummary_NeedsOnlyASignIn_AndPassesTheClientId()
    {
        var sent = new List<GetClientSummaryQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetClientSummaryQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<SummaryModel>, CancellationToken>((query, _) => sent.Add((GetClientSummaryQuery)query))
            .ReturnsAsync(new SummaryModel());
        var id = Guid.NewGuid();

        var response = await CreateGetRequest(BaseUrl().Add(ClientController.ControllerMainPath).Add(id).Add(ClientController.SummaryPath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(id, Assert.Single(sent).ClientId);
    }

    [Fact]
    public async Task GetClientSummary_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(BaseUrl().Add(ClientController.ControllerMainPath).Add(Guid.NewGuid()).Add(ClientController.SummaryPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetJobSummary_WithViewKanbanBoard_ReturnsOk_AndPassesTheJobId()
    {
        var sent = new List<GetJobSummaryQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetJobSummaryQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<SummaryModel>, CancellationToken>((query, _) => sent.Add((GetJobSummaryQuery)query))
            .ReturnsAsync(new SummaryModel());
        var id = Guid.NewGuid();

        var response = await CreateGetRequest(BaseUrl().Add(JobController.ControllerMainPath).Add(id).Add(JobController.SummaryPath))
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(id, Assert.Single(sent).JobId);
    }

    [Fact]
    public async Task GetJobSummary_WithoutViewKanbanBoard_ReturnsForbidden()
    {
        var response = await CreateGetRequest(BaseUrl().Add(JobController.ControllerMainPath).Add(Guid.NewGuid()).Add(JobController.SummaryPath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<GetJobSummaryQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetBoard_PassesTheClientAndFacilityIdsOn()
    {
        var sent = new List<ListBoardTicketQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListBoardTicketQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ListItemsModel<TicketModel>>, CancellationToken>((query, _) => sent.Add((ListBoardTicketQuery)query))
            .ReturnsAsync(Fake.Of<ListItemsModel<TicketModel>>());
        var path = BaseUrl().Add(TicketController.ControllerMainPath).Add(TicketController.BoardPath);
        var clientId = Guid.NewGuid();
        var facilityId = Guid.NewGuid();

        await AssertOkResponse(await CreateGetRequest($"{path}?clientId={clientId}&facilityId={facilityId}").WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));
        await AssertOkResponse(await CreateGetRequest(path).WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));

        Assert.Equal(clientId, sent[0].ClientId);
        Assert.Equal(facilityId, sent[0].FacilityId);
        Assert.Null(sent[1].ClientId);
        Assert.Null(sent[1].FacilityId);
    }

    [Fact]
    public async Task GetEndingSoon_AndTimeline_PassTheClientIdOn()
    {
        var ending = new List<ListEndingSoonAssignmentRedeploymentQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListEndingSoonAssignmentRedeploymentQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<EndingSoonModel>, CancellationToken>((query, _) => ending.Add((ListEndingSoonAssignmentRedeploymentQuery)query))
            .ReturnsAsync(new EndingSoonModel());
        var timeline = new List<GetAssignmentTimelineQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetAssignmentTimelineQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<AssignmentTimelineModel>, CancellationToken>((query, _) => timeline.Add((GetAssignmentTimelineQuery)query))
            .ReturnsAsync(new AssignmentTimelineModel { Today = new DateOnly(2026, 10, 8), From = new DateOnly(2026, 9, 8), To = new DateOnly(2027, 6, 8), MarkerHorizonEnd = new DateOnly(2027, 1, 8) });
        var clientId = Guid.NewGuid();

        await AssertOkResponse(await CreateGetRequest($"{BaseUrl().Add(AssignmentController.ControllerMainPath).Add(AssignmentController.EndingSoonPath)}?clientId={clientId}").WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));
        await AssertOkResponse(await CreateGetRequest($"{BaseUrl().Add(AssignmentController.ControllerMainPath).Add(AssignmentController.TimelinePath)}?clientId={clientId}").WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));

        Assert.Equal(clientId, Assert.Single(ending).ClientId);
        Assert.Equal(clientId, Assert.Single(timeline).ClientId);
        Assert.Equal(string.Empty, timeline[0].Facility);
    }
}
