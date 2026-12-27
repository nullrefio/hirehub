using System.Net;
using Moq;
using Nullref.HireHub.Services.Core.Features.Setup.Models;
using Nullref.HireHub.Services.Core.Features.StarterSetup.Commands;
using Nullref.HireHub.Services.Core.Features.StarterSetup.Models;
using Nullref.HireHub.Services.Core.Features.StarterSetup.Utilities;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>SetupController (Chunk 48 status, starter wizard options and steps): every action is [HasPermission(ManageCompanySettings)].
/// The mediator is mocked, so the wizard's real work is covered by StarterSetupServiceTests.</summary>
public class SetupControllerIT : IntegrationTestBase
{
    public SetupControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(SetupController.ControllerMainPath).Add(SetupController.StatusPath);

    [Fact]
    public async Task GetStatus_WithManageCompanySettingsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ManageCompanySettings)
            .SendAsync(_client);

        await AssertOkResponse<SetupStatusModel>(response);
    }

    [Fact]
    public async Task GetStatus_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task GetStatus_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    private static TestUrl OptionsPath => BaseUrl().Add(SetupController.ControllerMainPath).Add(SetupController.StarterOptionsPath);

    private static TestUrl StepPath(string step) => BaseUrl().Add(SetupController.ControllerMainPath).Add(SetupController.StarterStepsPath).Add(step);

    [Fact]
    public async Task GetStarterOptions_WithManageCompanySettingsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(OptionsPath)
            .WithPermission(PermissionConstants.ManageCompanySettings)
            .SendAsync(_client);

        await AssertOkResponse<StarterOptionsModel>(response);
    }

    [Fact]
    public async Task GetStarterOptions_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(OptionsPath)
            .WithPermission(PermissionConstants.ManageJobs)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task RunStarterStep_WithManageCompanySettingsPermission_ReturnsTheStepResult()
    {
        _mediator.Setup(x => x.Send(It.IsAny<RunStepStarterSetupCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StarterStepResultModel { Step = "roles", Created = 6, Skipped = 0, Message = "Created 6 role(s); 0 already there." });

        var response = await CreatePostRequest(StepPath("roles"), new StarterSelectionModel { RoleKeys = ["executive"] })
            .WithPermission(PermissionConstants.ManageCompanySettings)
            .SendAsync(_client);

        await AssertOkResponse<StarterStepResultModel>(response);
        _mediator.Verify(x => x.Send(It.IsAny<RunStepStarterSetupCommand>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RunStarterStep_WhenTheSelectionIsInvalid_ReturnsBadRequest()
    {
        _mediator.Setup(x => x.Send(It.IsAny<RunStepStarterSetupCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new StarterSetupException("Pick at least one pipeline."));

        var response = await CreatePostRequest(StepPath("pipelines"), new StarterSelectionModel())
            .WithPermission(PermissionConstants.ManageCompanySettings)
            .SendAsync(_client);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task RunStarterStep_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreatePostRequest(StepPath("roles"), new StarterSelectionModel())
            .WithPermission(PermissionConstants.ManageRoles)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task RunStarterStep_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(StepPath("roles"), new StarterSelectionModel())
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }
}
