using Moq;
using Nullref.HireHub.Services.Core.Features.SavedView.Commands;
using Nullref.HireHub.Services.Core.Features.SavedView.Models;
using Nullref.HireHub.Infrastructure;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// SavedViewController — every action carries [HasPermissionSkipValidate], not [HasPermission]
/// (AGENTS.md Chunk 5, TIER0-CHUNK5-SPEC.md §0 Decision 7): any authenticated user may create/
/// list/apply their own or a tenant-shared view; ownership inside SavedViewService is the real
/// access-control story for Update/Delete, not exercised at this HTTP layer. So every happy-path
/// test below uses .WithPermission() with ZERO arguments — a real, authenticated user with no
/// permissions at all — to prove these actions work for "any authenticated user", not merely for
/// a privileged one. Every action still 401s when unauthenticated (relies on
/// UserFederationMiddleware/UserContextMiddleware populating UserContextService.UserId for any
/// authenticated request, permission or not).
/// </summary>
public class SavedViewControllerIT : IntegrationTestBase
{
    public SavedViewControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(SavedViewController.ControllerMainPath);

    [Fact]
    public async Task List_AnyAuthenticatedUser_ReturnsOk()
    {
        var response = await CreateGetRequest($"{DomainPath}?subject={SavedViewSubjectConstants.TicketBoard}")
            .WithPermission()
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task List_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{DomainPath}?subject={SavedViewSubjectConstants.TicketBoard}")
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    private async Task<Guid> CreateSavedViewAsync()
    {
        var model = new CreateSavedViewModel
        {
            Name = $"View-{Guid.NewGuid():N}",
            ShareScope = SavedViewShareScopeConstants.Private,
            Subject = SavedViewSubjectConstants.TicketBoard,
            FilterAst = new FilterNodeModel
            {
                NodeType = FilterNodeTypeConstants.Compare,
                Field = FilterFieldConstants.AssignedToUserId,
                Operator = FilterOperatorConstants.IsNotNull,
            },
        };
        var response = await CreatePostRequest(DomainPath, model)
            .WithPermission()
            .SendAsync(_client);
        var created = await response.Content.ReadFromJsonAsync<SavedViewModel>(EnumAwareJsonOptions);
        return created!.Id;
    }

    [Fact]
    public async Task Create_AnyAuthenticatedUser_ReturnsOk()
    {
        var model = new CreateSavedViewModel
        {
            Name = $"View-{Guid.NewGuid():N}",
            ShareScope = SavedViewShareScopeConstants.Private,
            Subject = SavedViewSubjectConstants.TicketBoard,
            FilterAst = new FilterNodeModel
            {
                NodeType = FilterNodeTypeConstants.Compare,
                Field = FilterFieldConstants.AssignedToUserId,
                Operator = FilterOperatorConstants.IsNotNull,
            },
        };

        var response = await CreatePostRequest(DomainPath, model)
            .WithPermission()
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Create_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new CreateSavedViewModel
        {
            Name = "x",
            ShareScope = SavedViewShareScopeConstants.Private,
            Subject = SavedViewSubjectConstants.TicketBoard,
            FilterAst = new FilterNodeModel
            {
                NodeType = FilterNodeTypeConstants.Compare,
                Field = FilterFieldConstants.AssignedToUserId,
                Operator = FilterOperatorConstants.IsNotNull,
            },
        };

        var response = await CreatePostRequest(DomainPath, model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Get_OwnerReturnsOk()
    {
        // Arrange — the same "real, zero-permission but authenticated" identity created and owns
        // this view (TestUserProvisioner caches one UserId per permission SET, so a second
        // .WithPermission() call within this test class reuses the same fabricated owner).
        var id = await CreateSavedViewAsync();

        var response = await CreateGetRequest($"{DomainPath}/{id}")
            .WithPermission()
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
    public async Task Update_OwnerReturnsOk()
    {
        var id = await CreateSavedViewAsync();
        var model = new UpdateSavedViewModel
        {
            Name = "Renamed",
            ShareScope = SavedViewShareScopeConstants.Tenant,
            FilterAst = new FilterNodeModel
            {
                NodeType = FilterNodeTypeConstants.Compare,
                Field = FilterFieldConstants.AssignedToUserId,
                Operator = FilterOperatorConstants.IsNotNull,
            },
        };

        var response = await CreatePutRequest($"{DomainPath}/{id}", model)
            .WithPermission()
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
    {
        var model = new UpdateSavedViewModel
        {
            Name = "Renamed",
            ShareScope = SavedViewShareScopeConstants.Private,
            FilterAst = new FilterNodeModel
            {
                NodeType = FilterNodeTypeConstants.Compare,
                Field = FilterFieldConstants.AssignedToUserId,
                Operator = FilterOperatorConstants.IsNotNull,
            },
        };

        var response = await CreatePutRequest(DomainPath.AddGuid(), model)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Delete_OwnerReturnsNoContent()
    {
        var id = await CreateSavedViewAsync();

        var response = await CreateDeleteRequest($"{DomainPath}/{id}")
            .WithPermission()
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

    [Fact]
    public async Task SaveGridState_AnyAuthenticatedUser_ReturnsOk_AndSendsTheCommandWithTheBody()
    {
        var id = Guid.NewGuid();
        SaveGridStateSavedViewCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<SaveGridStateSavedViewCommand>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<SavedViewModel>, CancellationToken>((command, _) => sent = (SaveGridStateSavedViewCommand)command)
            .ReturnsAsync(Fake.Of<SavedViewModel>());

        var response = await CreateRequest(HttpMethod.Put, $"{DomainPath}/{id}/{SavedViewController.GridStatePath}",
                new SaveSavedViewGridStateModel { Columns = ["job", "stage"], Sort = "stage:desc" })
            .WithPermission()
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.NotNull(sent);
        Assert.Equal(id, sent!.Id);
        Assert.Equal(["job", "stage"], sent.Model.Columns);
        Assert.Equal("stage:desc", sent.Model.Sort);
    }

    [Fact]
    public async Task SaveGridState_UnknownColumn_IsUnprocessable_WithTheCode()
    {
        _mediator.Setup(x => x.Send(It.IsAny<SaveGridStateSavedViewCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Nullref.HireHub.Services.Models.CodedUnprocessableException("grid_columns_invalid", "'password' is not a grid column."));

        var response = await CreateRequest(HttpMethod.Put, $"{DomainPath}/{Guid.NewGuid()}/{SavedViewController.GridStatePath}", new SaveSavedViewGridStateModel { Columns = ["password"] })
            .WithPermission()
            .SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("grid_columns_invalid", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SaveGridState_SomeoneElsesView_IsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<SaveGridStateSavedViewCommand>(), It.IsAny<CancellationToken>())).ThrowsAsync(new KeyNotFoundException("SavedView not found."));

        var response = await CreateRequest(HttpMethod.Put, $"{DomainPath}/{Guid.NewGuid()}/{SavedViewController.GridStatePath}", new SaveSavedViewGridStateModel { Columns = ["job"] })
            .WithPermission()
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task SaveGridState_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateRequest(HttpMethod.Put, $"{DomainPath}/{Guid.NewGuid()}/{SavedViewController.GridStatePath}", new SaveSavedViewGridStateModel { Columns = ["job"] })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task SaveQueuePin_AnyAuthenticatedUser_ReturnsOk_AndSendsTheCommandWithTheBody()
    {
        var id = Guid.NewGuid();
        SaveQueuePinSavedViewCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<SaveQueuePinSavedViewCommand>(), It.IsAny<CancellationToken>()))
            .Callback<MediatR.IRequest<SavedViewModel>, CancellationToken>((command, _) => sent = (SaveQueuePinSavedViewCommand)command)
            .ReturnsAsync(Fake.Of<SavedViewModel>());

        var response = await CreateRequest(HttpMethod.Put, $"{DomainPath}/{id}/{SavedViewController.QueuePinPath}", new SaveSavedViewQueuePinModel { Pinned = true })
            .WithPermission()
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.NotNull(sent);
        Assert.Equal(id, sent!.Id);
        Assert.True(sent.Model.Pinned);
    }

    [Fact]
    public async Task SaveQueuePin_BeyondTheLimit_IsUnprocessable_WithTheCode()
    {
        _mediator.Setup(x => x.Send(It.IsAny<SaveQueuePinSavedViewCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Nullref.HireHub.Services.Models.CodedUnprocessableException("queue_pin_limit", "You can pin at most 10 views as queues."));

        var response = await CreateRequest(HttpMethod.Put, $"{DomainPath}/{Guid.NewGuid()}/{SavedViewController.QueuePinPath}", new SaveSavedViewQueuePinModel { Pinned = true })
            .WithPermission()
            .SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("queue_pin_limit", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SaveQueuePin_SomeoneElsesView_IsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<SaveQueuePinSavedViewCommand>(), It.IsAny<CancellationToken>())).ThrowsAsync(new KeyNotFoundException("SavedView not found."));

        var response = await CreateRequest(HttpMethod.Put, $"{DomainPath}/{Guid.NewGuid()}/{SavedViewController.QueuePinPath}", new SaveSavedViewQueuePinModel { Pinned = true })
            .WithPermission()
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task SaveQueuePin_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateRequest(HttpMethod.Put, $"{DomainPath}/{Guid.NewGuid()}/{SavedViewController.QueuePinPath}", new SaveSavedViewQueuePinModel { Pinned = true })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }
}
