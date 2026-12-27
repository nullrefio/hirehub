using Moq;
using Nullref.HireHub.Services.Core.Features.Chat.Commands;
using Nullref.HireHub.Services.Core.Features.Chat.Models;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>ChatChannelController (Chunk 50b): reads take ManageCompanySettings or ManageAutomations (the automation editor's
/// channel picker), every write and the test send take ManageCompanySettings only. IMediator is mocked, so this proves routing
/// and the permission attributes; behaviour is in Services.Core.Tests.</summary>
public class ChatChannelControllerIT : IntegrationTestBase
{
    public ChatChannelControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(ChatChannelController.ControllerMainPath);

    private static SaveChatChannelModel ValidModel() => new()
    {
        Name = "Recruiting",
        Provider = ChatProviderConstants.Slack,
        WebhookUrl = "https://hooks.slack.com/services/T000/B000/xxxx",
        Events = [ChatEventKindConstants.NewApplication],
    };

    [Theory]
    [InlineData(PermissionConstants.ManageCompanySettings)]
    [InlineData(PermissionConstants.ManageAutomations)]
    public async Task List_WithEitherReadPermission_ReturnsOk(PermissionConstants permission)
    {
        var response = await CreateGetRequest(DomainPath).WithPermission(permission).SendAsync(_client);
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task List_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath).WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client);
        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task List_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath).WithInvalidAuthorizationHeader().SendAsync(_client);
        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Get_WithManageAutomationsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath.Add(Guid.NewGuid())).WithPermission(PermissionConstants.ManageAutomations).SendAsync(_client);
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Create_WithManageCompanySettingsPermission_ReturnsOkAndPassesTheModelOn()
    {
        _mediator.Setup(x => x.Send(It.IsAny<CreateChatChannelCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CreateChatChannelCommand command, CancellationToken _) => new ChatChannelModel
            {
                Id = Guid.NewGuid(),
                Name = command.Model.Name,
                Provider = command.Model.Provider,
                WebhookUrlHint = "xxxx",
            });

        var response = await CreatePostRequest(DomainPath, ValidModel()).WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client);

        var json = await AssertOkResponse(response);
        var result = json.ToObject<ChatChannelModel>();
        Assert.Equal("Recruiting", result!.Name);
        // The wire model has no property that could carry the address back.
        Assert.DoesNotContain("hooks.slack.com", json.ToString());
    }

    [Fact]
    public async Task Create_WithOnlyManageAutomationsPermission_ReturnsForbidden()
    {
        var response = await CreatePostRequest(DomainPath, ValidModel()).WithPermission(PermissionConstants.ManageAutomations).SendAsync(_client);
        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Create_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(DomainPath, ValidModel()).WithInvalidAuthorizationHeader().SendAsync(_client);
        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Update_WithManageCompanySettingsPermission_ReturnsOk()
    {
        var response = await CreatePutRequest(DomainPath.Add(Guid.NewGuid()), ValidModel()).WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client);
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Update_WithOnlyManageAutomationsPermission_ReturnsForbidden()
    {
        var response = await CreatePutRequest(DomainPath.Add(Guid.NewGuid()), ValidModel()).WithPermission(PermissionConstants.ManageAutomations).SendAsync(_client);
        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Delete_WithManageCompanySettingsPermission_ReturnsNoContent()
    {
        var response = await CreateDeleteRequest(DomainPath.Add(Guid.NewGuid())).WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client);
        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task Delete_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateDeleteRequest(DomainPath.Add(Guid.NewGuid())).WithPermission(PermissionConstants.ManageAutomations).SendAsync(_client);
        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Test_WithManageCompanySettingsPermission_ReturnsOk()
    {
        var response = await CreatePostRequest(DomainPath.Add(Guid.NewGuid()).Add("test"), new { }).WithPermission(PermissionConstants.ManageCompanySettings).SendAsync(_client);
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Test_WithOnlyManageAutomationsPermission_ReturnsForbidden()
    {
        var response = await CreatePostRequest(DomainPath.Add(Guid.NewGuid()).Add("test"), new { }).WithPermission(PermissionConstants.ManageAutomations).SendAsync(_client);
        await AssertForbiddenResponse(response);
    }
}
