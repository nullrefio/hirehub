using Nullref.HireHub.Services.Core.Features.Role.Models;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>RoleController — every action [HasPermission(ManageRoles)]. Update/Delete each carry
/// a local try/catch mapping RoleNotEditableException to 400; not exercised here (would need a
/// non-editable seeded role — e.g. one of the three default Admin/Recruiter/Manager roles — and
/// this batch prioritizes the permission-gating shape over that business-rule branch).</summary>
public class RoleControllerIT : IntegrationTestBase
{
    public RoleControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(RoleController.ControllerMainPath);

    [Fact]
    public async Task List_WithManageRolesPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ManageRoles)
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
    public async Task Create_WithManageRolesPermission_ReturnsOk()
    {
        var model = new CreateRoleModel { Name = $"Role-{Guid.NewGuid():N}", Permissions = [PermissionConstants.ViewCandidates] };

        var response = await CreatePostRequest(DomainPath, model)
            .WithPermission(PermissionConstants.ManageRoles)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Create_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new CreateRoleModel { Name = $"Role-{Guid.NewGuid():N}" };

        var response = await CreatePostRequest(DomainPath, model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    private async Task<Guid> CreateEditableRoleAsync()
    {
        var createModel = new CreateRoleModel { Name = $"Role-{Guid.NewGuid():N}", Permissions = [] };
        var createResponse = await CreatePostRequest(DomainPath, createModel)
            .WithPermission(PermissionConstants.ManageRoles)
            .SendAsync(_client);
        var created = await createResponse.Content.ReadFromJsonAsync<RoleModel>();
        return created!.Id;
    }

    [Fact]
    public async Task Update_WithManageRolesPermission_ReturnsOk()
    {
        var roleId = await CreateEditableRoleAsync();
        var model = new UpdateRoleModel { Name = "Renamed Role", Permissions = [PermissionConstants.ViewCandidates] };

        var response = await CreatePutRequest($"{DomainPath}/{roleId}", model)
            .WithPermission(PermissionConstants.ManageRoles)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new UpdateRoleModel { Name = "Renamed Role" };

        var response = await CreatePutRequest(DomainPath.AddGuid(), model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Delete_WithManageRolesPermission_ReturnsNoContent()
    {
        var roleId = await CreateEditableRoleAsync();

        var response = await CreateDeleteRequest($"{DomainPath}/{roleId}")
            .WithPermission(PermissionConstants.ManageRoles)
            .SendAsync(_client);

        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task Delete_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateDeleteRequest(DomainPath.AddGuid())
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }
}
