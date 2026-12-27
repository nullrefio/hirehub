using Moq;
using Nullref.HireHub.Services.Core.Features.Offer.Commands;
using Nullref.HireHub.Services.Core.Features.Offer.Models;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Covers OfferLetterTemplateController's plain CRUD surface — every action gated by
/// PermissionConstants.ExtendOffer (per the controller's own class doc comment, Decision 11).
/// Subject/Body bodies deliberately avoid any {{...}} token so SaveOfferLetterTemplateModel's
/// own IValidatableObject check (OfferLetterTokens.FindDisallowedTokens) never fires — token
/// allow-list validation itself is out of scope for this controller-level IT pass.</summary>
public class OfferLetterTemplateControllerIT : IntegrationTestBase
{
    public OfferLetterTemplateControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(OfferLetterTemplateController.ControllerMainPath);

    private async Task<Guid> CreateOfferLetterTemplateAsync(string name = "Standard Offer")
    {
        var response = await CreatePostRequest(DomainPath, new SaveOfferLetterTemplateModel
        {
            Name = name,
            Subject = "Your offer",
            Body = "We are pleased to offer you a position.",
        })
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        var json = await AssertOkResponse(response);
        return json.ToObject<OfferLetterTemplateModel>()!.Id;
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
        var id = await CreateOfferLetterTemplateAsync();

        var response = await CreateGetRequest(DomainPath.Add(id))
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var id = await CreateOfferLetterTemplateAsync();

        var response = await CreateGetRequest(DomainPath.Add(id))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Get_WithWrongPermission_ReturnsForbidden()
    {
        var id = await CreateOfferLetterTemplateAsync();

        var response = await CreateGetRequest(DomainPath.Add(id))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Create_WithExtendOfferPermission_ReturnsOk()
    {
        _mediator.Setup(x => x.Send(It.IsAny<CreateOfferLetterTemplateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CreateOfferLetterTemplateCommand command, CancellationToken _) => new OfferLetterTemplateModel
            {
                Id = Guid.NewGuid(),
                Name = command.Model.Name,
                Subject = command.Model.Subject,
                Body = command.Model.Body,
            });

        var response = await CreatePostRequest(DomainPath, new SaveOfferLetterTemplateModel
        {
            Name = "Executive Offer",
            Subject = "Your executive offer",
            Body = "We are pleased to offer you an executive position.",
        })
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        var json = await AssertOkResponse(response);
        var result = json.ToObject<OfferLetterTemplateModel>();
        Assert.Equal("Executive Offer", result!.Name);
    }

    [Fact]
    public async Task Create_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(DomainPath, new SaveOfferLetterTemplateModel
        {
            Name = "Executive Offer",
            Subject = "Your executive offer",
            Body = "We are pleased to offer you an executive position.",
        })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Create_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreatePostRequest(DomainPath, new SaveOfferLetterTemplateModel
        {
            Name = "Executive Offer",
            Subject = "Your executive offer",
            Body = "We are pleased to offer you an executive position.",
        })
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Update_WithExtendOfferPermission_ReturnsOk()
    {
        var id = await CreateOfferLetterTemplateAsync();

        _mediator.Setup(x => x.Send(It.IsAny<UpdateOfferLetterTemplateCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((UpdateOfferLetterTemplateCommand command, CancellationToken _) => new OfferLetterTemplateModel
            {
                Id = command.Id,
                Name = command.Model.Name,
                Subject = command.Model.Subject,
                Body = command.Model.Body,
            });

        var response = await CreatePutRequest(DomainPath.Add(id), new SaveOfferLetterTemplateModel
        {
            Name = "Standard Offer v2",
            Subject = "Your updated offer",
            Body = "We are pleased to offer you a position, updated.",
        })
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        var json = await AssertOkResponse(response);
        var result = json.ToObject<OfferLetterTemplateModel>();
        Assert.Equal("Standard Offer v2", result!.Name);
    }

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
    {
        var id = await CreateOfferLetterTemplateAsync();

        var response = await CreatePutRequest(DomainPath.Add(id), new SaveOfferLetterTemplateModel
        {
            Name = "Standard Offer v2",
            Subject = "Your updated offer",
            Body = "We are pleased to offer you a position, updated.",
        })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Update_WithWrongPermission_ReturnsForbidden()
    {
        var id = await CreateOfferLetterTemplateAsync();

        var response = await CreatePutRequest(DomainPath.Add(id), new SaveOfferLetterTemplateModel
        {
            Name = "Standard Offer v2",
            Subject = "Your updated offer",
            Body = "We are pleased to offer you a position, updated.",
        })
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Delete_WithExtendOfferPermission_ReturnsNoContent()
    {
        var id = await CreateOfferLetterTemplateAsync();

        var response = await CreateDeleteRequest(DomainPath.Add(id))
            .WithPermission(PermissionConstants.ExtendOffer)
            .SendAsync(_client);

        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task Delete_Unauthenticated_ReturnsUnauthorized()
    {
        var id = await CreateOfferLetterTemplateAsync();

        var response = await CreateDeleteRequest(DomainPath.Add(id))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Delete_WithWrongPermission_ReturnsForbidden()
    {
        var id = await CreateOfferLetterTemplateAsync();

        var response = await CreateDeleteRequest(DomainPath.Add(id))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }
}
