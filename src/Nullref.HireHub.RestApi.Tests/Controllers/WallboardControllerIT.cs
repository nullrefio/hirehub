using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.Wallboard.Commands;
using Nullref.HireHub.Services.Core.Features.Wallboard.Models;
using Nullref.HireHub.Services.Core.Features.Wallboard.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 63e: <c>GET wallboard</c> needs a signed-in staff user and no permission; the time zone in the query string reaches the service; no token is a 401.</summary>
public class WallboardControllerIT : IntegrationTestBase
{
    public WallboardControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(WallboardController.ControllerMainPath);

    [Fact]
    public async Task Get_ZeroPermissionUser_ReturnsOk_WithNoTimeZoneByDefault()
    {
        var sent = new List<GetWallboardQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetWallboardQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<WallboardModel>, CancellationToken>((query, _) => sent.Add((GetWallboardQuery)query))
            .ReturnsAsync(new WallboardModel());

        var response = await CreateGetRequest($"{DomainPath}")
            .WithPermission()
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.True(string.IsNullOrEmpty(Assert.Single(sent).TimeZone));
    }

    [Fact]
    public async Task Get_ReturnsThePlacementMap_AsCountsAndFacilityNamesOnly()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetWallboardQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WallboardModel
            {
                PlacementMap = new WallboardPlacementMapModel
                {
                    TotalHeads = 3, UnmappedFacilityCount = 1,
                    Facilities = [new WallboardPlacementFacilityModel { Name = "Riverside", State = "OR", Latitude = 45.5, Longitude = -122.6, HeadsNow = 3, EndingBand = PlacementEndingBandConstants.Later, OpenOpenings = 1 }],
                },
            });

        var json = await (await CreateGetRequest($"{DomainPath}").WithPermission().SendAsync(_client)).Content.ReadAsStringAsync();

        Assert.Contains("\"placementMap\":{\"totalHeads\":3,\"totalOpenOpenings\":0,\"unmappedFacilityCount\":1,\"facilities\":[{\"name\":\"Riverside\",\"state\":\"OR\",\"latitude\":45.5,\"longitude\":-122.6,\"headsNow\":3,\"endingBand\":\"Later\",\"openOpenings\":1}]}", json);
    }

    [Fact]
    public async Task Get_PassesTheTimeZoneOn()
    {
        var sent = new List<GetWallboardQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetWallboardQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<WallboardModel>, CancellationToken>((query, _) => sent.Add((GetWallboardQuery)query))
            .ReturnsAsync(new WallboardModel());

        await AssertOkResponse(await CreateGetRequest($"{DomainPath}?timeZone=America/Chicago")
            .WithPermission()
            .SendAsync(_client));

        Assert.Equal("America/Chicago", Assert.Single(sent).TimeZone);
    }

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<GetWallboardQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---- kiosk-token management: Manage Company Settings only ----

    [Fact]
    public async Task KioskToken_Get_Create_AndDelete_WithManageCompanySettings_ReachTheService()
    {
        var created = false;
        var deleted = false;
        _mediator.Setup(x => x.Send(It.IsAny<GetStatusWallboardKioskQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WallboardKioskStatusModel { IsActive = true, CreatedAt = DateTime.UtcNow });
        _mediator.Setup(x => x.Send(It.IsAny<CreateWallboardKioskCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<WallboardKioskTokenModel>, CancellationToken>((_, _) => created = true)
            .ReturnsAsync(new WallboardKioskTokenModel { Token = "plain-token-once", CreatedAt = DateTime.UtcNow });
        _mediator.Setup(x => x.Send(It.IsAny<DeleteWallboardKioskCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Unit>, CancellationToken>((_, _) => deleted = true)
            .ReturnsAsync(Unit.Value);

        await AssertOkResponse(await CreateGetRequest($"{DomainPath}/{WallboardController.KioskTokenPath}").WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client));

        var post = await CreatePostRequest($"{DomainPath}/{WallboardController.KioskTokenPath}", new { }).WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client);
        await AssertOkResponse(post);
        Assert.Contains("no-store", post.Headers.CacheControl!.ToString());
        Assert.Contains("plain-token-once", await post.Content.ReadAsStringAsync());

        await AssertNoContentResponse(await CreateDeleteRequest($"{DomainPath}/{WallboardController.KioskTokenPath}").WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client));

        Assert.True(created);
        Assert.True(deleted);
    }

    [Fact]
    public async Task KioskToken_WithoutManageCompanySettings_IsForbidden_AndNothingReachesTheService()
    {
        await AssertForbiddenResponse(await CreateGetRequest($"{DomainPath}/{WallboardController.KioskTokenPath}").WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));
        await AssertForbiddenResponse(await CreatePostRequest($"{DomainPath}/{WallboardController.KioskTokenPath}", new { }).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));
        await AssertForbiddenResponse(await CreateDeleteRequest($"{DomainPath}/{WallboardController.KioskTokenPath}").WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<CreateWallboardKioskCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        _mediator.Verify(x => x.Send(It.IsAny<DeleteWallboardKioskCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task KioskToken_Unauthenticated_IsUnauthorized()
    {
        await AssertUnauthorizedResponse(await CreateGetRequest($"{DomainPath}/{WallboardController.KioskTokenPath}").WithInvalidAuthorizationHeader().SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateDeleteRequest($"{DomainPath}/{WallboardController.KioskTokenPath}").WithInvalidAuthorizationHeader().SendAsync(_client));
    }
}
