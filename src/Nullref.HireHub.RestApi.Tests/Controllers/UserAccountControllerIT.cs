using Nullref.HireHub.Services.Core.Features.UserAccount.Models;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// UserAccountController — Me() is deliberately ungated ([HasPermissionSkipValidate], works for
/// any authenticated user; see the action's own doc comment). List/Get/Create/Update all carry
/// [HasPermission(ManageUsers)]. ListDirectory is the one exception, gated on
/// [HasPermission(ViewKanbanBoard)] instead — see its own doc comment.
/// </summary>
public class UserAccountControllerIT : IntegrationTestBase
{
    public UserAccountControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(UserAccountController.ControllerMainPath);

    [Fact]
    public async Task Me_AnyAuthenticatedUser_ReturnsOk()
    {
        // Zero-permission identity — Me() must work even for a user with no grants at all.
        var response = await CreateGetRequest($"{DomainPath}/{UserAccountController.MePath}")
            .WithPermission()
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Me_ZeroPermissionUser_ReturnsEmptyRolesAndPermissions()
    {
        var response = await CreateGetRequest($"{DomainPath}/{UserAccountController.MePath}")
            .WithPermission()
            .SendAsync(_client);
        var me = await response.Content.ReadFromJsonAsync<CurrentUserModel>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } });

        Assert.NotNull(me);
        Assert.NotNull(me!.Roles);
        Assert.Empty(me.Roles);
        Assert.Empty(me.Permissions);
    }

    [Fact]
    public async Task Me_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath}/{UserAccountController.MePath}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task List_WithManageUsersPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ManageUsers)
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
    public async Task Get_WithManageUsersPermission_ReturnsOk()
    {
        // The zero-permission user Me() creates above is itself a real UserAccount row this
        // factory's TestUserProvisioner cached — reuse it rather than seeding a fresh one.
        var meResponse = await CreateGetRequest($"{DomainPath}/{UserAccountController.MePath}")
            .WithPermission()
            .SendAsync(_client);
        var me = await meResponse.Content.ReadFromJsonAsync<CurrentUserModel>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } });

        var response = await CreateGetRequest($"{DomainPath}/{me!.UserId}")
            .WithPermission(PermissionConstants.ManageUsers)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(DomainPath.AddGuid())
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Create_WithManageUsersPermission_ReturnsOk()
    {
        var model = new CreateUserAccountModel
        {
            Email = $"{Guid.NewGuid():N}@example.com",
            FirstName = "New",
            LastName = "Hire",
            Password = "Sup3r$ecurePassw0rd!",
        };

        var response = await CreatePostRequest(DomainPath, model)
            .WithPermission(PermissionConstants.ManageUsers)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Create_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new CreateUserAccountModel { Email = "x@example.com", FirstName = "A", LastName = "B", Password = "Sup3r$ecurePassw0rd!" };

        var response = await CreatePostRequest(DomainPath, model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Update_WithManageUsersPermission_ReturnsOk()
    {
        var meResponse = await CreateGetRequest($"{DomainPath}/{UserAccountController.MePath}")
            .WithPermission()
            .SendAsync(_client);
        var me = await meResponse.Content.ReadFromJsonAsync<CurrentUserModel>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } });
        var model = new UpdateUserAccountModel { FirstName = "Updated", LastName = "Name", IsActive = true };

        var response = await CreatePutRequest($"{DomainPath}/{me!.UserId}", model)
            .WithPermission(PermissionConstants.ManageUsers)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new UpdateUserAccountModel { FirstName = "Updated", LastName = "Name", IsActive = true };

        var response = await CreatePutRequest(DomainPath.AddGuid(), model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task ListDirectory_WithViewKanbanBoardPermission_ReturnsOk()
    {
        var response = await CreateGetRequest($"{DomainPath}/{UserAccountController.DirectoryPath}")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task ListDirectory_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest($"{DomainPath}/{UserAccountController.DirectoryPath}")
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task ListDirectory_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath}/{UserAccountController.DirectoryPath}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }
}
