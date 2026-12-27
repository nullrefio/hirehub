using MediatR;
using Moq;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Commands;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 70: <c>PUT credential-types/{id}/role</c> (ManageCompanySettings, like every credential-type write), and that the list still carries each type's role. The mediator is mocked: these check the route, the permission attribute, model binding and that
/// the id and the role reach the service.</summary>
public class CredentialTypeControllerIT : IntegrationTestBase
{
    public CredentialTypeControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static string RolePath(Guid id) => BaseUrl().Add(CredentialTypeController.ControllerMainPath).Add(id).Add("role");

    private List<UpdateRoleCredentialTypeCommand> CaptureRole()
    {
        var sent = new List<UpdateRoleCredentialTypeCommand>();
        _mediator.Setup(x => x.Send(It.IsAny<UpdateRoleCredentialTypeCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<CredentialTypeModel>, CancellationToken>((command, _) => sent.Add((UpdateRoleCredentialTypeCommand)command))
            .ReturnsAsync(new CredentialTypeModel { Name = "Background check", Role = CredentialTypeRoleConstants.BackgroundCheck });
        return sent;
    }

    [Fact]
    public async Task PutRole_WithManageCompanySettings_ReturnsOk_AndPassesTheIdAndTheRole()
    {
        var sent = CaptureRole();
        var id = Guid.NewGuid();

        var response = await CreatePutRequest(RolePath(id), new SetCredentialTypeRoleModel { Role = CredentialTypeRoleConstants.BackgroundCheck })
            .WithPermission(PermissionConstants.ManageCompanySettings)
            .SendAsync(_client);

        var model = await AssertOkResponse<CredentialTypeModel>(response);
        Assert.Equal(CredentialTypeRoleConstants.BackgroundCheck, model.Role);
        var command = Assert.Single(sent);
        Assert.Equal((id, (CredentialTypeRoleConstants?)CredentialTypeRoleConstants.BackgroundCheck), (command.Id, command.Model.Role));
    }

    [Fact]
    public async Task PutRole_WithANullRole_ClearsIt()
    {
        var sent = CaptureRole();

        var response = await CreatePutRequest(RolePath(Guid.NewGuid()), new SetCredentialTypeRoleModel { Role = null })
            .WithPermission(PermissionConstants.ManageCompanySettings)
            .SendAsync(_client);

        await AssertOkResponse<CredentialTypeModel>(response);
        Assert.Null(Assert.Single(sent).Model.Role);
    }

    [Theory]
    [InlineData(PermissionConstants.ViewCandidates)]
    [InlineData(PermissionConstants.ManageJobs)]
    [InlineData(PermissionConstants.ManageClients)]
    [InlineData(PermissionConstants.ViewAnalytics)]
    public async Task PutRole_WithoutManageCompanySettings_ReturnsForbidden(PermissionConstants permission)
    {
        var sent = CaptureRole();

        var response = await CreatePutRequest(RolePath(Guid.NewGuid()), new SetCredentialTypeRoleModel { Role = CredentialTypeRoleConstants.Competency })
            .WithPermission(permission)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        Assert.Empty(sent);
    }

    [Fact]
    public async Task PutRole_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePutRequest(RolePath(Guid.NewGuid()), new SetCredentialTypeRoleModel())
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task List_CarriesTheRoleOfEachType_AsAName()
    {
        _mediator.Setup(x => x.Send(It.IsAny<ListCredentialTypeQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ListItemsModel<CredentialTypeModel> { Items = [new CredentialTypeModel { Name = "Background check", Role = CredentialTypeRoleConstants.BackgroundCheck }, new CredentialTypeModel { Name = "BLS" }] });

        var response = await CreateGetRequest(BaseUrl().Add(CredentialTypeController.ControllerMainPath).ToString())
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"role\":\"BackgroundCheck\"", json);
        Assert.Contains("\"role\":null", json);
    }
}
