using Moq;
using Nullref.HireHub.Services.Core.Features.Offer.Commands;
using Nullref.HireHub.Services.Core.Features.Offer.Models;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Covers OfferDeclineReasonController's plain CRUD surface — every action gated by
/// PermissionConstants.ExtendOffer (see the controller's own class doc comment: "ExtendOffer-
/// gated, same reasoning as OfferLetterTemplateController").</summary>
public class OfferDeclineReasonControllerIT : IntegrationTestBase
{
    public OfferDeclineReasonControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(OfferDeclineReasonController.ControllerMainPath);

    private async Task<Guid> CreateOfferDeclineReasonAsync(string name = "Compensation too low")
    {
        var response = await CreatePostRequest(DomainPath, new SaveOfferDeclineReasonModel { Name = name })
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        var json = await AssertOkResponse(response);
        return json.ToObject<OfferDeclineReasonModel>()!.Id;
    }

    [Fact]
    public async Task List_WithExtendOfferPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task List_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task List_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Get_WithExtendOfferPermission_ReturnsOk()
    {
        var id = await CreateOfferDeclineReasonAsync();

        var response = await CreateGetRequest(DomainPath.Add(id))
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var id = await CreateOfferDeclineReasonAsync();

        var response = await CreateGetRequest(DomainPath.Add(id))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Get_WithWrongPermission_ReturnsForbidden()
    {
        var id = await CreateOfferDeclineReasonAsync();

        var response = await CreateGetRequest(DomainPath.Add(id))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Create_WithExtendOfferPermission_ReturnsOk()
    {
        _mediator.Setup(x => x.Send(It.IsAny<CreateOfferDeclineReasonCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CreateOfferDeclineReasonCommand command, CancellationToken _) => new OfferDeclineReasonModel
            {
                Id = Guid.NewGuid(),
                Name = command.Model.Name,
            });

        var response = await CreatePostRequest(DomainPath, new SaveOfferDeclineReasonModel { Name = "Counter-offer accepted" })
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        var json = await AssertOkResponse(response);
        var result = json.ToObject<OfferDeclineReasonModel>();
        Assert.Equal("Counter-offer accepted", result!.Name);
    }

    [Fact]
    public async Task Create_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(DomainPath, new SaveOfferDeclineReasonModel { Name = "Counter-offer accepted" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Create_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreatePostRequest(DomainPath, new SaveOfferDeclineReasonModel { Name = "Counter-offer accepted" })
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Update_WithExtendOfferPermission_ReturnsOk()
    {
        var id = await CreateOfferDeclineReasonAsync();

        _mediator.Setup(x => x.Send(It.IsAny<UpdateOfferDeclineReasonCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((UpdateOfferDeclineReasonCommand command, CancellationToken _) => new OfferDeclineReasonModel
            {
                Id = command.Id,
                Name = command.Model.Name,
            });

        var response = await CreatePutRequest(DomainPath.Add(id), new SaveOfferDeclineReasonModel { Name = "Relocation declined" })
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        var json = await AssertOkResponse(response);
        var result = json.ToObject<OfferDeclineReasonModel>();
        Assert.Equal("Relocation declined", result!.Name);
    }

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
    {
        var id = await CreateOfferDeclineReasonAsync();

        var response = await CreatePutRequest(DomainPath.Add(id), new SaveOfferDeclineReasonModel { Name = "Relocation declined" })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Update_WithWrongPermission_ReturnsForbidden()
    {
        var id = await CreateOfferDeclineReasonAsync();

        var response = await CreatePutRequest(DomainPath.Add(id), new SaveOfferDeclineReasonModel { Name = "Relocation declined" })
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Delete_WithExtendOfferPermission_ReturnsNoContent()
    {
        var id = await CreateOfferDeclineReasonAsync();

        var response = await CreateDeleteRequest(DomainPath.Add(id))
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task Delete_Unauthenticated_ReturnsUnauthorized()
    {
        var id = await CreateOfferDeclineReasonAsync();

        var response = await CreateDeleteRequest(DomainPath.Add(id))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Delete_WithWrongPermission_ReturnsForbidden()
    {
        var id = await CreateOfferDeclineReasonAsync();

        var response = await CreateDeleteRequest(DomainPath.Add(id))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }
}
