using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>EmailTemplateController: List/Get/Create/Update/Delete, all
/// [HasPermission(ManageOutcomeReasons)]. Request bodies deliberately contain no "{{...}}" tokens
/// at all, so SaveEmailTemplateModel.Validate()'s EmailTemplateTokens allow-list check never has
/// anything to reject - it's a fixed catalog this test doesn't need to enumerate.</summary>
public class EmailTemplateControllerIT : IntegrationTestBase
{
    public EmailTemplateControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(EmailTemplateController.ControllerMainPath);

    #region [ List ]

    [Fact]
    public async Task List_WithManageOutcomeReasonsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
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

    #region [ Get ]

    [Fact]
    public async Task Get_WithManageOutcomeReasonsPermission_ReturnsOk()
    {
        Guid templateId;
        using (var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId))
        {
            var entity = new Nullref.HireHub.DataStorage.TenantDataContext.Entity.EmailTemplate
            {
                Name = $"Template {Guid.NewGuid():N}",
                Subject = "Hello",
                Body = "Hello there",
            };
            context.EmailTemplate.Add(entity);
            context.SaveChanges();
            templateId = entity.Id;
        }

        var response = await CreateGetRequest($"{DomainPath}/{templateId}")
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath}/{Guid.NewGuid()}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    #endregion

    #region [ Create ]

    [Fact]
    public async Task Create_WithManageOutcomeReasonsPermission_ReturnsOk()
    {
        var model = new
        {
            Name = $"Template {Guid.NewGuid():N}",
            Subject = "Interview invite",
            Body = "Please schedule your interview.",
        };

        var response = await CreatePostRequest(DomainPath, model)
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        // Create returns 200 OK (Ok(...)), not CreatedAtAction - matches
        // `return Ok(await emailTemplateService.Create(model));`.
        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Create_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new { Name = $"Template {Guid.NewGuid():N}", Subject = "Subject", Body = "Body" };

        var response = await CreatePostRequest(DomainPath, model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Create_WithWrongPermission_ReturnsForbidden()
    {
        var model = new { Name = $"Template {Guid.NewGuid():N}", Subject = "Subject", Body = "Body" };

        var response = await CreatePostRequest(DomainPath, model)
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ Update ]

    [Fact]
    public async Task Update_WithManageOutcomeReasonsPermission_ReturnsOk()
    {
        Guid templateId;
        using (var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId))
        {
            var entity = new Nullref.HireHub.DataStorage.TenantDataContext.Entity.EmailTemplate
            {
                Name = $"Template {Guid.NewGuid():N}",
                Subject = "Hello",
                Body = "Hello there",
            };
            context.EmailTemplate.Add(entity);
            context.SaveChanges();
            templateId = entity.Id;
        }

        var model = new
        {
            Name = $"Template {Guid.NewGuid():N}",
            Subject = "Updated subject",
            Body = "Updated body",
        };

        var response = await CreatePutRequest($"{DomainPath}/{templateId}", model)
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new { Name = $"Template {Guid.NewGuid():N}", Subject = "Subject", Body = "Body" };

        var response = await CreatePutRequest($"{DomainPath}/{Guid.NewGuid()}", model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Update_WithWrongPermission_ReturnsForbidden()
    {
        var model = new { Name = $"Template {Guid.NewGuid():N}", Subject = "Subject", Body = "Body" };

        var response = await CreatePutRequest($"{DomainPath}/{Guid.NewGuid()}", model)
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    #endregion

    #region [ Delete ]

    [Fact]
    public async Task Delete_WithManageOutcomeReasonsPermission_ReturnsNoContent()
    {
        Guid templateId;
        using (var context = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId))
        {
            var entity = new Nullref.HireHub.DataStorage.TenantDataContext.Entity.EmailTemplate
            {
                Name = $"Template {Guid.NewGuid():N}",
                Subject = "Hello",
                Body = "Hello there",
            };
            context.EmailTemplate.Add(entity);
            context.SaveChanges();
            templateId = entity.Id;
        }

        var response = await CreateDeleteRequest($"{DomainPath}/{templateId}")
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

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
