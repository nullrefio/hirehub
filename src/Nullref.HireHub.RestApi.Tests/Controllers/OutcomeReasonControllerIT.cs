using Moq;
using Nullref.HireHub.Services.Core.Features.Email.Commands;
using Nullref.HireHub.Services.Core.Features.Email.Models;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Covers OutcomeReasonController's plain CRUD surface — every action gated by
/// PermissionConstants.ManageOutcomeReasons. List's stageKind filter is deliberately optional
/// (no [Required] — see rest-api-batch-4.md's own note: adding one would 400 an omitted query
/// string instead of falling through as null), so this covers both the filtered and unfiltered
/// shapes of List.</summary>
public class OutcomeReasonControllerIT : IntegrationTestBase
{
    public OutcomeReasonControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(OutcomeReasonController.ControllerMainPath);

    private async Task<Guid> CreateOutcomeReasonAsync(string name = "Failed background check")
    {
        var response = await CreatePostRequest(DomainPath, new SaveOutcomeReasonModel
        {
            Name = name,
            StageKind = StageKindConstants.Rejected,
        })
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        var json = await AssertOkResponse(response);
        return json.ToObject<OutcomeReasonModel>()!.Id;
    }

    [Fact]
    public async Task List_WithManageOutcomeReasonsPermission_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath)
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task List_WithStageKindFilter_ReturnsOk()
    {
        var response = await CreateGetRequest(DomainPath.AddQuery("stageKind", nameof(StageKindConstants.Rejected)))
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

    [Fact]
    public async Task Get_WithManageOutcomeReasonsPermission_ReturnsOk()
    {
        var id = await CreateOutcomeReasonAsync();

        var response = await CreateGetRequest(DomainPath.Add(id))
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertOkResponse(response);
    }

    [Fact]
    public async Task Get_Unauthenticated_ReturnsUnauthorized()
    {
        var id = await CreateOutcomeReasonAsync();

        var response = await CreateGetRequest(DomainPath.Add(id))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Get_WithWrongPermission_ReturnsForbidden()
    {
        var id = await CreateOutcomeReasonAsync();

        var response = await CreateGetRequest(DomainPath.Add(id))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Create_WithManageOutcomeReasonsPermission_ReturnsOk()
    {
        _mediator.Setup(x => x.Send(It.IsAny<CreateOutcomeReasonCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CreateOutcomeReasonCommand command, CancellationToken _) => new OutcomeReasonModel
            {
                Id = Guid.NewGuid(),
                Name = command.Model.Name,
                StageKind = command.Model.StageKind,
            });

        var response = await CreatePostRequest(DomainPath, new SaveOutcomeReasonModel
        {
            Name = "Declined counter-offer",
            StageKind = StageKindConstants.Rejected,
        })
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        var json = await AssertOkResponse(response);
        var result = json.ToObject<OutcomeReasonModel>();
        Assert.Equal("Declined counter-offer", result!.Name);
    }

    [Fact]
    public async Task Create_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(DomainPath, new SaveOutcomeReasonModel
        {
            Name = "Declined counter-offer",
            StageKind = StageKindConstants.Rejected,
        })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Create_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreatePostRequest(DomainPath, new SaveOutcomeReasonModel
        {
            Name = "Declined counter-offer",
            StageKind = StageKindConstants.Rejected,
        })
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Update_WithManageOutcomeReasonsPermission_ReturnsOk()
    {
        var id = await CreateOutcomeReasonAsync();

        _mediator.Setup(x => x.Send(It.IsAny<UpdateOutcomeReasonCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((UpdateOutcomeReasonCommand command, CancellationToken _) => new OutcomeReasonModel
            {
                Id = command.Id,
                Name = command.Model.Name,
                StageKind = command.Model.StageKind,
            });

        var response = await CreatePutRequest(DomainPath.Add(id), new SaveOutcomeReasonModel
        {
            Name = "Failed background check (updated)",
            StageKind = StageKindConstants.Rejected,
        })
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        var json = await AssertOkResponse(response);
        var result = json.ToObject<OutcomeReasonModel>();
        Assert.Equal("Failed background check (updated)", result!.Name);
    }

    [Fact]
    public async Task Update_Unauthenticated_ReturnsUnauthorized()
    {
        var id = await CreateOutcomeReasonAsync();

        var response = await CreatePutRequest(DomainPath.Add(id), new SaveOutcomeReasonModel
        {
            Name = "Failed background check (updated)",
            StageKind = StageKindConstants.Rejected,
        })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Update_WithWrongPermission_ReturnsForbidden()
    {
        var id = await CreateOutcomeReasonAsync();

        var response = await CreatePutRequest(DomainPath.Add(id), new SaveOutcomeReasonModel
        {
            Name = "Failed background check (updated)",
            StageKind = StageKindConstants.Rejected,
        })
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    [Fact]
    public async Task Delete_WithManageOutcomeReasonsPermission_ReturnsNoContent()
    {
        var id = await CreateOutcomeReasonAsync();

        var response = await CreateDeleteRequest(DomainPath.Add(id))
            .WithPermission(PermissionConstants.ManageOutcomeReasons)
            .SendAsync(_client);

        await AssertNoContentResponse(response);
    }

    [Fact]
    public async Task Delete_Unauthenticated_ReturnsUnauthorized()
    {
        var id = await CreateOutcomeReasonAsync();

        var response = await CreateDeleteRequest(DomainPath.Add(id))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task Delete_WithWrongPermission_ReturnsForbidden()
    {
        var id = await CreateOutcomeReasonAsync();

        var response = await CreateDeleteRequest(DomainPath.Add(id))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }
}
