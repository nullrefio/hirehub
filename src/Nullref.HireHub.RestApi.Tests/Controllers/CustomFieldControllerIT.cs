using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>CustomFieldController: List/Create/Update/Delete, all [HasPermission(ManageCustomFields)].</summary>
public class CustomFieldControllerIT : IntegrationTestBase
{
    public CustomFieldControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(CustomFieldController.ControllerMainPath);

    #region [ List ]

    [Fact]
    public async Task List_WithManageCustomFieldsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ManageCustomFields)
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
    public async Task List_WithViewKanbanBoardPermission_ReturnsOk()
    {
        // The built-in Recruiter role holds ViewKanbanBoard but no Manage* permission and must still be able to read.
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task List_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ Create ]

    [Fact]
    public async Task Create_WithManageCustomFieldsPermission_ReturnsOk()
    {
        var model = new
        {
            Name = $"Field {Guid.NewGuid():N}",
            Type = CustomFieldTypeConstants.Text,
            IsRequired = false,
            DisplayOrder = 0,
            IsConfidential = false,
        };

        var response = await CreatePostRequest(DomainPath, model)
            .WithPermission(PermissionConstants.ManageCustomFields)
            .SendAsync(_client);

        // Create returns 200 OK with the created model (Ok(...), not CreatedAtAction) - matches
        // the controller's own `return Ok(await customFieldService.Create(model));`.
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Create_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new { Name = "Field", Type = CustomFieldTypeConstants.Text, IsRequired = false, DisplayOrder = 0, IsConfidential = false };

        var response = await CreatePostRequest(DomainPath, model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Create_WithWrongPermission_ReturnsForbidden()
    {
        var model = new { Name = "Field", Type = CustomFieldTypeConstants.Text, IsRequired = false, DisplayOrder = 0, IsConfidential = false };

        var response = await CreatePostRequest(DomainPath, model)
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ Update ]

    [Fact]
    public async Task Update_WithManageCustomFieldsPermission_ReturnsOk()
    {
        // Arrange - a real CustomField row this test can update, seeded directly against the
        // same InMemory TenantDataContext the factory seeded (scaffold notes' second worked
        // example pattern).
        Guid fieldId;
        using (var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId))
        {
            var entity = new Nullref.HireHub.DataStorage.TenantDataContext.Entity.CustomField
            {
                Name = $"Field {Guid.NewGuid():N}",
                Type = CustomFieldTypeConstants.Text,
                IsRequired = false,
                DisplayOrder = 0,
                IsConfidential = false,
            };
            context.CustomField.Add(entity);
            context.SaveChanges();
            fieldId = entity.Id;
        }

        var model = new { Name = "Renamed", IsRequired = true, DisplayOrder = 1, IsConfidential = false };

        // Act
        var response = await CreatePutRequest($"{DomainPath}/{fieldId}", model)
            .WithPermission(PermissionConstants.ManageCustomFields)
            .SendAsync(_client);

        // Assert
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new { Name = "Renamed", IsRequired = true, DisplayOrder = 1, IsConfidential = false };

        var response = await CreatePutRequest($"{DomainPath}/{Guid.NewGuid()}", model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Update_WithWrongPermission_ReturnsForbidden()
    {
        var model = new { Name = "Renamed", IsRequired = true, DisplayOrder = 1, IsConfidential = false };

        // A wrong permission 403s from CheckPermissionFilter before the controller ever tries to
        // load the (non-existent) field, so no fixture is needed for this case.
        var response = await CreatePutRequest($"{DomainPath}/{Guid.NewGuid()}", model)
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ Delete ]

    [Fact]
    public async Task Delete_WithManageCustomFieldsPermission_ReturnsNoContent()
    {
        // Arrange
        Guid fieldId;
        using (var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId))
        {
            var entity = new Nullref.HireHub.DataStorage.TenantDataContext.Entity.CustomField
            {
                Name = $"Field {Guid.NewGuid():N}",
                Type = CustomFieldTypeConstants.Text,
                IsRequired = false,
                DisplayOrder = 0,
                IsConfidential = false,
            };
            context.CustomField.Add(entity);
            context.SaveChanges();
            fieldId = entity.Id;
        }

        // Act
        var response = await CreateDeleteRequest($"{DomainPath}/{fieldId}")
            .WithPermission(PermissionConstants.ManageCustomFields)
            .SendAsync(_client);

        // Assert
        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task Delete_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateDeleteRequest($"{DomainPath}/{Guid.NewGuid()}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Delete_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateDeleteRequest($"{DomainPath}/{Guid.NewGuid()}")
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion
}
