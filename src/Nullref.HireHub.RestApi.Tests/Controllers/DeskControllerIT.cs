using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.Desk.Models;
using Nullref.HireHub.Services.Core.Features.Desk.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 55a: <c>GET desk/me</c> is the caller's own page, so any signed-in user may call it (no permission); the time zone in the query string reaches the service; no token is a 401.</summary>
public class DeskControllerIT : IntegrationTestBase
{
    public DeskControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(DeskController.ControllerMainPath);

    [Fact]
    public async Task GetMe_ZeroPermissionUser_ReturnsOk_WithNoTimeZoneByDefault()
    {
        var sent = new List<GetMineDeskQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetMineDeskQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<DeskModel>, CancellationToken>((query, _) => sent.Add((GetMineDeskQuery)query))
            .ReturnsAsync(new DeskModel());

        var response = await CreateGetRequest($"{DomainPath}/{DeskController.MePath}")
            .WithPermission()
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.True(string.IsNullOrEmpty(Assert.Single(sent).TimeZone));
    }

    [Fact]
    public async Task GetMe_PassesTheTimeZoneOn()
    {
        var sent = new List<GetMineDeskQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetMineDeskQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<DeskModel>, CancellationToken>((query, _) => sent.Add((GetMineDeskQuery)query))
            .ReturnsAsync(new DeskModel());

        await AssertOkResponse(await CreateGetRequest($"{DomainPath}/{DeskController.MePath}?timeZone=America/Chicago")
            .WithPermission()
            .SendAsync(_client));

        Assert.Equal("America/Chicago", Assert.Single(sent).TimeZone);
    }

    [Fact]
    public async Task GetMe_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath}/{DeskController.MePath}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<GetMineDeskQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
