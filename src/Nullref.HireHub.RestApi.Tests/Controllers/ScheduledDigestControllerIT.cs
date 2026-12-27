using System.Net;
using MediatR;
using Moq;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Commands;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Models;
using Nullref.HireHub.Services.Core.Features.ScheduledDigest.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// Chunk 63d: the weekly digest routes. The mediator is mocked: these check that any signed-in user (no permission) reaches every action, the command each one sends with its body, that no token is a 401, and the coded errors the service raises
/// (the limit is a 422, spread without the permissions a 403, someone else's digest a 404). The slot rule, the permission rules and the audit are the service's and are covered in Services.Core.Tests.
/// </summary>
public class ScheduledDigestControllerIT : IntegrationTestBase
{
    public ScheduledDigestControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(ScheduledDigestController.ControllerMainPath);

    private static ScheduledDigestModel Digest(Guid? id = null) => new()
    {
        Id = id ?? Guid.NewGuid(), DayOfWeek = 1, Hour = 8, TimeZone = "UTC", Channel = DigestChannelConstants.Email, Sections = [DigestSectionConstants.Desk], IsActive = true,
    };

    private static SaveScheduledDigestModel Body() => new() { DayOfWeek = 1, Hour = 8, TimeZone = "America/Chicago", Channel = DigestChannelConstants.Email, Sections = [DigestSectionConstants.Desk, DigestSectionConstants.Queues] };

    [Fact]
    public async Task List_AndOptions_AreForAnySignedInUser_AndNoTokenIsUnauthorized()
    {
        _mediator.Setup(x => x.Send(It.IsAny<ListMineScheduledDigestQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ListItemsModel<ScheduledDigestModel> { Items = [Digest()] });
        _mediator.Setup(x => x.Send(It.IsAny<GetOptionsScheduledDigestQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync(new DigestOptionsModel { MaxDigests = 10 });

        await AssertOkResponse(await CreateGetRequest(DomainPath).WithPermission().SendAsync(_client));
        await AssertOkResponse(await CreateGetRequest($"{DomainPath}/{ScheduledDigestController.OptionsPath}").WithPermission().SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(DomainPath).WithInvalidAuthorizationHeader().SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest($"{DomainPath}/{ScheduledDigestController.OptionsPath}").WithInvalidAuthorizationHeader().SendAsync(_client));
    }

    [Fact]
    public async Task Create_SendsTheBody_AndMapsTheCodedErrors()
    {
        CreateScheduledDigestCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<CreateScheduledDigestCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ScheduledDigestModel>, CancellationToken>((command, _) => sent = (CreateScheduledDigestCommand)command)
            .ReturnsAsync(Digest());

        await AssertOkResponse(await CreatePostRequest(DomainPath, Body()).WithPermission().SendAsync(_client));
        await AssertUnauthorizedResponse(await CreatePostRequest(DomainPath, Body()).WithInvalidAuthorizationHeader().SendAsync(_client));
        Assert.Equal(("America/Chicago", 2), (sent!.Model.TimeZone, sent.Model.Sections.Count));

        _mediator.Setup(x => x.Send(It.IsAny<CreateScheduledDigestCommand>(), It.IsAny<CancellationToken>())).ThrowsAsync(new Nullref.HireHub.Services.Models.CodedUnprocessableException("too_many_digests", "You can keep up to 10 digests."));
        var limit = await CreatePostRequest(DomainPath, Body()).WithPermission().SendAsync(_client);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, limit.StatusCode);
        Assert.Contains("too_many_digests", await limit.Content.ReadAsStringAsync());

        _mediator.Setup(x => x.Send(It.IsAny<CreateScheduledDigestCommand>(), It.IsAny<CancellationToken>())).ThrowsAsync(new Nullref.HireHub.Services.Models.CodedForbiddenException("spread_not_allowed", "The spread needs permissions."));
        var forbidden = await CreatePostRequest(DomainPath, Body()).WithPermission().SendAsync(_client);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Contains("spread_not_allowed", await forbidden.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Create_AnInvalidSchedule_IsABadRequest_AndNeverReachesTheService()
    {
        var bad = Body();
        bad.Hour = 30;

        var response = await CreatePostRequest(DomainPath, bad).WithPermission().SendAsync(_client);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        _mediator.Verify(x => x.Send(It.IsAny<CreateScheduledDigestCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Update_Delete_AndSendNow_SendTheId_AndSomeoneElsesDigestIsNotFound()
    {
        var id = Guid.NewGuid();
        UpdateScheduledDigestCommand? updated = null;
        DeleteScheduledDigestCommand? deleted = null;
        SendNowScheduledDigestCommand? sentNow = null;
        _mediator.Setup(x => x.Send(It.IsAny<UpdateScheduledDigestCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ScheduledDigestModel>, CancellationToken>((command, _) => updated = (UpdateScheduledDigestCommand)command)
            .ReturnsAsync(Digest(id));
        _mediator.Setup(x => x.Send(It.IsAny<DeleteScheduledDigestCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Unit>, CancellationToken>((command, _) => deleted = (DeleteScheduledDigestCommand)command)
            .ReturnsAsync(Unit.Value);
        _mediator.Setup(x => x.Send(It.IsAny<SendNowScheduledDigestCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<DigestSendResultModel>, CancellationToken>((command, _) => sentNow = (SendNowScheduledDigestCommand)command)
            .ReturnsAsync(new DigestSendResultModel { Sent = false, Error = "The e-mail could not be sent.", Digest = Digest(id) });

        await AssertOkResponse(await CreatePutRequest($"{DomainPath}/{id}", Body()).WithPermission().SendAsync(_client));
        await AssertNoContentResponse(await CreateDeleteRequest($"{DomainPath}/{id}").WithPermission().SendAsync(_client));
        var send = await CreatePostRequest($"{DomainPath}/{id}/{ScheduledDigestController.SendNowPath}", new { }).WithPermission().SendAsync(_client);
        await AssertOkResponse(send);
        Assert.Contains("The e-mail could not be sent.", await send.Content.ReadAsStringAsync());
        await AssertUnauthorizedResponse(await CreateDeleteRequest($"{DomainPath}/{id}").WithInvalidAuthorizationHeader().SendAsync(_client));

        Assert.Equal(id, updated!.Id);
        Assert.Equal(id, deleted!.Id);
        Assert.Equal(id, sentNow!.Id);

        _mediator.Setup(x => x.Send(It.IsAny<DeleteScheduledDigestCommand>(), It.IsAny<CancellationToken>())).ThrowsAsync(new KeyNotFoundException("Digest not found."));
        await AssertNotFoundResponse(await CreateDeleteRequest($"{DomainPath}/{Guid.NewGuid()}").WithPermission().SendAsync(_client));
    }
}
