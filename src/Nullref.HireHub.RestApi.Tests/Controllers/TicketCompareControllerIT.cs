using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.TicketCompare.Models;
using Nullref.HireHub.Services.Core.Features.TicketCompare.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 63f: <c>GET tickets/compare</c> needs ViewKanbanBoard like the grid, takes the repeated <c>ticketIds</c> parameter, is not shadowed by the ticket id route, and a ticket the caller cannot see is a 404.</summary>
public class TicketCompareControllerIT : IntegrationTestBase
{
    public TicketCompareControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(TicketController.ControllerMainPath).Add(TicketController.ComparePath);

    [Fact]
    public async Task GetCompare_WithViewKanbanBoardPermission_ReturnsOk_AndPassesTheTicketIdsOn()
    {
        var sent = new List<GetTicketCompareQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetTicketCompareQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<TicketCompareModel>, CancellationToken>((query, _) => sent.Add((GetTicketCompareQuery)query))
            .ReturnsAsync(new TicketCompareModel());
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        var response = await CreateGetRequest($"{DomainPath}?ticketIds={a}&ticketIds={b}")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal([a, b], Assert.Single(sent).Query.TicketIds);
    }

    [Fact]
    public async Task GetCompare_WithWrongPermission_ReturnsForbidden_AndSendsNothing()
    {
        var response = await CreateGetRequest($"{DomainPath}?ticketIds={Guid.NewGuid()}&ticketIds={Guid.NewGuid()}")
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<GetTicketCompareQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetCompare_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath}?ticketIds={Guid.NewGuid()}&ticketIds={Guid.NewGuid()}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetCompare_ForATicketTheCallerCannotSee_IsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetTicketCompareQuery>(), It.IsAny<CancellationToken>())).ThrowsAsync(new KeyNotFoundException("Ticket not found."));

        await AssertNotFoundResponse(await CreateGetRequest($"{DomainPath}?ticketIds={Guid.NewGuid()}&ticketIds={Guid.NewGuid()}")
            .WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));
    }
}
