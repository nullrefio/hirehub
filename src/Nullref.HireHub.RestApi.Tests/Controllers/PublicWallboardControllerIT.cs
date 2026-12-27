using MediatR;
using Moq;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Wallboard.Models;
using Nullref.HireHub.Services.Core.Features.Wallboard.Queries;
using AdminDataContextType = Nullref.HireHub.DataStorage.AdminDataContext.AdminDataContext;
using AdminEntity = Nullref.HireHub.DataStorage.AdminDataContext.Entity;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// Chunk 63e follow-up: <c>GET public/{tenantSlug}/wallboard</c> is anonymous (no auth header of any kind), takes the kiosk token from the <c>X-Kiosk-Token</c> header only (a token in the query string is ignored), is never cached, answers 404 for an
/// unknown tenant and for a token the service refuses, and passes the time zone on. What the service does with the token is WallboardKioskServiceTests' job.
/// </summary>
public class PublicWallboardControllerIT : IntegrationTestBase
{
    private const string ValidSlug = "acme-wallboard-test";

    public PublicWallboardControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
        SeedTenant();
    }

    private void SeedTenant()
    {
        using var context = AdminDataContextType.Create(_factory.AdminOptions);
        if (context.Tenant.Any(x => x.Slug == ValidSlug))
            return;

        context.Tenant.Add(new AdminEntity.Tenant { Name = "Acme Wallboard Co", Slug = ValidSlug, IsCreated = true });
        context.SaveChanges();
    }

    private static string Url(string slug) => $"{BaseUrl().Add(PublicWallboardController.PublicPath).Add(slug).Add(PublicWallboardController.ControllerMainPath)}";

    private List<GetPublicWallboardKioskQuery> CaptureQueries()
    {
        var sent = new List<GetPublicWallboardKioskQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetPublicWallboardKioskQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<WallboardModel>, CancellationToken>((query, _) => sent.Add((GetPublicWallboardKioskQuery)query))
            .ReturnsAsync(new WallboardModel());
        return sent;
    }

    [Fact]
    public async Task Get_WithTheTokenInTheHeader_NeedsNoSignIn_IsNeverCached_AndPassesTheTokenAndTimeZoneOn()
    {
        var sent = CaptureQueries();
        var request = CreateGetRequest($"{Url(ValidSlug)}?timeZone=America/Chicago");
        request.Headers.Add(PublicWallboardController.KioskTokenHeader, "the-kiosk-token");

        var response = await request.SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
        var query = Assert.Single(sent);
        Assert.Equal("the-kiosk-token", query.Token);
        Assert.Equal("America/Chicago", query.TimeZone);
    }

    [Fact]
    public async Task Get_ATokenInTheQueryString_IsIgnored()
    {
        var sent = CaptureQueries();

        await AssertOkResponse(await CreateGetRequest($"{Url(ValidSlug)}?token=leaked&kioskToken=leaked").SendAsync(_client));

        Assert.True(string.IsNullOrEmpty(Assert.Single(sent).Token));
    }

    [Fact]
    public async Task Get_TheServiceRefusingTheToken_Is404()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetPublicWallboardKioskQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new EntityNotFoundException(nameof(PublicWallboardController)));
        var request = CreateGetRequest(Url(ValidSlug));
        request.Headers.Add(PublicWallboardController.KioskTokenHeader, "wrong");

        await AssertNotFoundResponse(await request.SendAsync(_client));
    }

    [Fact]
    public async Task Get_UnknownTenantSlug_Is404_AndTheServiceIsNeverReached()
    {
        var request = CreateGetRequest(Url("no-such-tenant"));
        request.Headers.Add(PublicWallboardController.KioskTokenHeader, "anything");

        await AssertNotFoundRouteResponse(await request.SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetPublicWallboardKioskQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
