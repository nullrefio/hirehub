using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.Assignment.Commands;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 54c: the ending-soon redeployment queue. <c>GET assignments/ending-soon</c> needs ViewCandidates; <c>POST assignments/{id}/redeploy</c> and <c>.../redeploy-outcome</c> need EditCandidates. The mediator is mocked, so
/// these check routes, permission attributes, model binding and that the body reaches the service.</summary>
public class AssignmentRedeploymentControllerIT : IntegrationTestBase
{
    public AssignmentRedeploymentControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl AssignmentsPath => BaseUrl().Add(AssignmentController.ControllerMainPath);

    private static TestUrl EndingSoonPath => AssignmentsPath.Add(AssignmentController.EndingSoonPath);

    // ---- GET assignments/ending-soon

    [Fact]
    public async Task GetEndingSoon_WithViewCandidates_ReturnsOk_AndDefaultsTo28Days()
    {
        var sent = new List<ListEndingSoonAssignmentRedeploymentQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListEndingSoonAssignmentRedeploymentQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<EndingSoonModel>, CancellationToken>((query, _) => sent.Add((ListEndingSoonAssignmentRedeploymentQuery)query))
            .ReturnsAsync(new EndingSoonModel());

        var response = await CreateGetRequest(EndingSoonPath)
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(28, Assert.Single(sent).Days);
    }

    [Fact]
    public async Task GetEndingSoon_PassesTheLookAheadOn()
    {
        var sent = new List<ListEndingSoonAssignmentRedeploymentQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListEndingSoonAssignmentRedeploymentQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<EndingSoonModel>, CancellationToken>((query, _) => sent.Add((ListEndingSoonAssignmentRedeploymentQuery)query))
            .ReturnsAsync(new EndingSoonModel());

        await AssertOkResponse(await CreateGetRequest($"{EndingSoonPath}?days=60")
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client));

        Assert.Equal(60, Assert.Single(sent).Days);
    }

    [Fact]
    public async Task GetEndingSoon_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(EndingSoonPath)
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<ListEndingSoonAssignmentRedeploymentQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetEndingSoon_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(EndingSoonPath)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    // ---- POST assignments/{id}/redeploy

    [Fact]
    public async Task Redeploy_WithEditCandidates_ReturnsOk_AndSendsTheAssignmentAndTheJob()
    {
        RedeployAssignmentRedeploymentCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<RedeployAssignmentRedeploymentCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<RedeployResultModel>, CancellationToken>((command, _) => sent = (RedeployAssignmentRedeploymentCommand)command)
            .ReturnsAsync(new RedeployResultModel());
        var assignmentId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var response = await CreatePostRequest(AssignmentsPath.Add(assignmentId).Add(AssignmentController.RedeployPath), new RedeployModel { JobId = jobId })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(assignmentId, sent!.AssignmentId);
        Assert.Equal(jobId, sent.Model.JobId);
    }

    [Fact]
    public async Task Redeploy_WithoutAJob_ReturnsBadRequest_AndNothingIsSent()
    {
        var response = await CreatePostRequest(AssignmentsPath.Add(Guid.NewGuid()).Add(AssignmentController.RedeployPath), new RedeployModel { JobId = Guid.Empty })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        _mediator.Verify(x => x.Send(It.IsAny<RedeployAssignmentRedeploymentCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Redeploy_WithViewCandidatesOnly_ReturnsForbidden()
    {
        var response = await CreatePostRequest(AssignmentsPath.Add(Guid.NewGuid()).Add(AssignmentController.RedeployPath), new RedeployModel { JobId = Guid.NewGuid() })
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<RedeployAssignmentRedeploymentCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---- POST assignments/{id}/redeploy-outcome

    [Fact]
    public async Task RecordOutcome_WithEditCandidates_ReturnsOk_AndSendsTheOutcomeAndNote()
    {
        RecordOutcomeAssignmentRedeploymentCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<RecordOutcomeAssignmentRedeploymentCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<RedeployOutcomeModel>, CancellationToken>((command, _) => sent = (RecordOutcomeAssignmentRedeploymentCommand)command)
            .ReturnsAsync(new RedeployOutcomeModel());
        var assignmentId = Guid.NewGuid();

        var response = await CreatePostRequest(AssignmentsPath.Add(assignmentId).Add(AssignmentController.RedeployOutcomePath),
                new RecordRedeployOutcomeModel { Outcome = RedeployOutcomeConstants.PlacedElsewhere, Note = "Took a contract nearer home" })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(assignmentId, sent!.AssignmentId);
        Assert.Equal(RedeployOutcomeConstants.PlacedElsewhere, sent.Model.Outcome);
        Assert.Equal("Took a contract nearer home", sent.Model.Note);
    }

    [Fact]
    public async Task RecordOutcome_WithViewCandidatesOnly_ReturnsForbidden()
    {
        var response = await CreatePostRequest(AssignmentsPath.Add(Guid.NewGuid()).Add(AssignmentController.RedeployOutcomePath),
                new RecordRedeployOutcomeModel { Outcome = RedeployOutcomeConstants.NotInterested })
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<RecordOutcomeAssignmentRedeploymentCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RecordOutcome_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreatePostRequest(AssignmentsPath.Add(Guid.NewGuid()).Add(AssignmentController.RedeployOutcomePath),
                new RecordRedeployOutcomeModel { Outcome = RedeployOutcomeConstants.NotInterested })
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }
}
