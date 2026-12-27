namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// Smoke test for the whole CustomWebApplicationFactory/IntegrationTestBase/TestAuthHandler
/// stack, against the simplest controller in this project (PermissionController: one [HttpGet]
/// action, [HasPermission(PermissionConstants.ManageRoles)]). This is what proves the stack
/// actually works end to end before other IT classes are built on top of it — see
/// _chunk-notes/rest-api-tests-scaffold.md for the full spec every future IT class should follow.
/// </summary>
public class PermissionControllerIT : IntegrationTestBase
{
    public PermissionControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(PermissionController.ControllerMainPath);

    [Fact]
    public async Task List_WithManageRolesPermission_ReturnsOk()
    {
        // Act
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ManageRoles)
            .SendAsync(_client);

        // Assert
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task List_Unauthenticated_ReturnsUnauthorized()
    {
        // Act
        var response = await CreateGetRequest(DomainPath)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        // Assert
        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task List_WithWrongPermission_ReturnsForbidden()
    {
        // Act — authenticated as a real user whose only permission is ViewCandidates, not
        // ManageRoles, exercising CheckPermissionFilter's real DB-backed
        // GetEffectivePermissions(...).Any(...) check.
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        // Assert
        await AssertForbiddenResponse(response);
    }
}
