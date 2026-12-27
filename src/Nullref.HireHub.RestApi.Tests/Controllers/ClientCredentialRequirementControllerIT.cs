using MediatR;
using Nullref.Common.ModelBases.Models;
using Moq;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 57c: <c>GET clients/{id}/credential-requirements</c> (any signed-in staff user) and <c>PUT</c> (ManageClients). The mediator is mocked: these check routes, permission attributes, model binding and that the ids and the
/// facility scope reach the service.</summary>
public class ClientCredentialRequirementControllerIT : IntegrationTestBase
{
    public ClientCredentialRequirementControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private string Path(Guid id) => BaseUrl().Add(ClientController.ControllerMainPath).Add(id).Add(ClientController.CredentialRequirementsPath);

    [Fact]
    public async Task Get_NeedsOnlyASignIn_AndPassesTheClientId()
    {
        var sent = new List<ListClientCredentialRequirementQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListClientCredentialRequirementQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ListItemsModel<ClientCredentialRequirementModel>>, CancellationToken>((query, _) => sent.Add((ListClientCredentialRequirementQuery)query))
            .ReturnsAsync(new ListItemsModel<ClientCredentialRequirementModel>());
        var id = Guid.NewGuid();

        var response = await CreateGetRequest(Path(id))
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse<ListItemsModel<ClientCredentialRequirementModel>>(response);
        Assert.Equal(id, Assert.Single(sent).ClientId);
    }

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(Path(Guid.NewGuid()))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Put_WithManageClients_ReturnsOk_AndPassesTheFacilityScope()
    {
        var sent = new List<ReplaceClientCredentialRequirementCommand>();
        _mediator.Setup(x => x.Send(It.IsAny<ReplaceClientCredentialRequirementCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ListItemsModel<ClientCredentialRequirementModel>>, CancellationToken>((command, _) => sent.Add((ReplaceClientCredentialRequirementCommand)command))
            .ReturnsAsync(new ListItemsModel<ClientCredentialRequirementModel>());
        var id = Guid.NewGuid();
        var facilityId = Guid.NewGuid();
        var typeId = Guid.NewGuid();

        var response = await CreatePutRequest(Path(id),
                new SetClientCredentialRequirementsModel { FacilityId = facilityId, Items = [new ClientCredentialRequirementInputModel { CredentialTypeId = typeId, IsRequired = false }] })
            .WithPermission(PermissionConstants.ManageClients)
            .SendAsync(_client);

        await AssertOkResponse<ListItemsModel<ClientCredentialRequirementModel>>(response);
        var command = Assert.Single(sent);
        Assert.Equal(id, command.ClientId);
        Assert.Equal(facilityId, command.Model.FacilityId);
        var item = Assert.Single(command.Model.Items);
        Assert.Equal(typeId, item.CredentialTypeId);
        Assert.False(item.IsRequired);
    }

    [Fact]
    public async Task Put_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreatePutRequest(Path(Guid.NewGuid()), new SetClientCredentialRequirementsModel())
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Put_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePutRequest(Path(Guid.NewGuid()), new SetClientCredentialRequirementsModel())
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }
}
