using MediatR;
using Moq;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Commands;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 67a: the reasons for calling a placement off. Read by anyone who works the board or edits candidates (the same OR-gate as the outcome reasons), changed only by ManageOutcomeReasons, and never deleted (there is no delete route).</summary>
public class AssignmentCancellationReasonControllerIT : IntegrationTestBase
{
    public AssignmentCancellationReasonControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl DomainPath => BaseUrl().Add(AssignmentCancellationReasonController.ControllerMainPath);

    private static SaveAssignmentCancellationReasonModel Body() => new() { Name = "Visa problem", DefaultCancelledBy = AssignmentCancelledByConstants.Clinician, IsActive = true, SortOrder = 8 };

    [Theory]
    [InlineData(PermissionConstants.ManageOutcomeReasons)]
    [InlineData(PermissionConstants.ViewKanbanBoard)]
    [InlineData(PermissionConstants.EditCandidates)]
    public async Task GetList_WithAnyOfTheThreeReadPermissions_ReturnsOk_AndByDefaultSendsOnlyActiveOnes(PermissionConstants permission)
    {
        var sent = new List<ListAssignmentCancellationReasonQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListAssignmentCancellationReasonQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ListItemsModel<AssignmentCancellationReasonModel>>, CancellationToken>((query, _) => sent.Add((ListAssignmentCancellationReasonQuery)query))
            .ReturnsAsync(new ListItemsModel<AssignmentCancellationReasonModel>());

        await AssertOkResponse(await CreateGetRequest(DomainPath).WithPermission(permission).SendAsync(_client));

        Assert.False(Assert.Single(sent).IncludeInactive);
    }

    [Fact]
    public async Task GetList_WithIncludeInactive_SendsIt()
    {
        var sent = new List<ListAssignmentCancellationReasonQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListAssignmentCancellationReasonQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ListItemsModel<AssignmentCancellationReasonModel>>, CancellationToken>((query, _) => sent.Add((ListAssignmentCancellationReasonQuery)query))
            .ReturnsAsync(new ListItemsModel<AssignmentCancellationReasonModel>());

        await AssertOkResponse(await CreateGetRequest(DomainPath.AddQuery("includeInactive", "true")).WithPermission(PermissionConstants.ManageOutcomeReasons).SendAsync(_client));

        Assert.True(Assert.Single(sent).IncludeInactive);
    }

    [Fact]
    public async Task GetList_Unauthenticated_ReturnsUnauthorized()
        => await AssertUnauthorizedResponse(await CreateGetRequest(DomainPath).WithInvalidAuthorizationHeader().SendAsync(_client));

    [Fact]
    public async Task GetList_WithViewCandidatesOnly_ReturnsForbidden()
        => await AssertForbiddenResponse(await CreateGetRequest(DomainPath).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));

    [Fact]
    public async Task Create_WithManageOutcomeReasons_ReturnsOk_AndSendsTheBody()
    {
        CreateAssignmentCancellationReasonCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<CreateAssignmentCancellationReasonCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<AssignmentCancellationReasonModel>, CancellationToken>((command, _) => sent = (CreateAssignmentCancellationReasonCommand)command)
            .ReturnsAsync(new AssignmentCancellationReasonModel());

        await AssertOkResponse(await CreatePostRequest(DomainPath, Body()).WithPermission(PermissionConstants.ManageOutcomeReasons).SendAsync(_client));

        Assert.Equal(("Visa problem", AssignmentCancelledByConstants.Clinician, 8), (sent!.Model.Name, sent.Model.DefaultCancelledBy, sent.Model.SortOrder));
    }

    [Fact]
    public async Task Update_WithManageOutcomeReasons_ReturnsOk_AndSendsTheIdAndBody()
    {
        UpdateAssignmentCancellationReasonCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<UpdateAssignmentCancellationReasonCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<AssignmentCancellationReasonModel>, CancellationToken>((command, _) => sent = (UpdateAssignmentCancellationReasonCommand)command)
            .ReturnsAsync(new AssignmentCancellationReasonModel());
        var id = Guid.NewGuid();

        await AssertOkResponse(await CreatePutRequest(DomainPath.Add(id), Body()).WithPermission(PermissionConstants.ManageOutcomeReasons).SendAsync(_client));

        Assert.Equal(id, sent!.Id);
    }

    [Theory]
    [InlineData(PermissionConstants.EditCandidates)]
    [InlineData(PermissionConstants.ViewKanbanBoard)]
    public async Task EveryChange_WithOnlyAReadPermission_ReturnsForbidden_AndSendsNothing(PermissionConstants permission)
    {
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await CreatePostRequest(DomainPath, Body()).WithPermission(permission).SendAsync(_client)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await CreatePutRequest(DomainPath.Add(Guid.NewGuid()), Body()).WithPermission(permission).SendAsync(_client)).StatusCode);

        _mediator.Verify(x => x.Send(It.IsAny<IRequest<AssignmentCancellationReasonModel>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_WithAnEmptyName_Is400()
    {
        var body = Body();
        body.Name = string.Empty;

        var response = await CreatePostRequest(DomainPath, body).WithPermission(PermissionConstants.ManageOutcomeReasons).SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ThereIsNoDeleteRoute_AReasonIsRetiredNeverDeleted()
    {
        var response = await CreateDeleteRequest(DomainPath.Add(Guid.NewGuid())).WithPermission(PermissionConstants.ManageOutcomeReasons).SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }
}
