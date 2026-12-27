using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.Assignment.Commands;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 67b: the facility evaluation routes. Reading needs ViewCandidates on the ticket's job, recording needs EditCandidates (the service adds ManageDoNotReturn for a Do Not Return change) and lifting a Do Not Return needs ManageDoNotReturn. The candidate summary needs ViewCandidates.</summary>
public class AssignmentEvaluationControllerIT : IntegrationTestBase
{
    public AssignmentEvaluationControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl EvaluationPath(Guid ticketId) => BaseUrl().Add(TicketController.ControllerMainPath).Add(ticketId).Add(TicketController.AssignmentPath).Add(TicketController.EvaluationPath);

    private static TestUrl SummaryPath(Guid candidateId) => BaseUrl().Add(CandidateController.ControllerMainPath).Add(candidateId).Add(CandidateController.EvaluationSummaryPath);

    private static SaveAssignmentEvaluationModel Body() => new() { Rating = 4, WouldRehire = true, Note = "Good" };

    [Fact]
    public async Task GetAssignmentEvaluations_WithViewCandidates_ReturnsOk_AndAsksForThatTicket()
    {
        var sent = new List<ListForTicketAssignmentEvaluationQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListForTicketAssignmentEvaluationQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<AssignmentEvaluationsModel>, CancellationToken>((query, _) => sent.Add((ListForTicketAssignmentEvaluationQuery)query))
            .ReturnsAsync(new AssignmentEvaluationsModel());
        var ticketId = Guid.NewGuid();

        await AssertOkResponse(await CreateGetRequest(EvaluationPath(ticketId)).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));

        Assert.Equal(ticketId, Assert.Single(sent).TicketId);
    }

    [Fact]
    public async Task GetAssignmentEvaluations_WithWrongPermission_ReturnsForbidden_AndUnauthenticatedIs401()
    {
        await AssertForbiddenResponse(await CreateGetRequest(EvaluationPath(Guid.NewGuid())).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(EvaluationPath(Guid.NewGuid())).WithInvalidAuthorizationHeader().SendAsync(_client));
        _mediator.Verify(x => x.Send(It.IsAny<ListForTicketAssignmentEvaluationQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAssignmentEvaluation_WithEditCandidates_ReturnsOk_AndSendsTheTicketAndTheBody()
    {
        SaveAssignmentEvaluationCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<SaveAssignmentEvaluationCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<AssignmentEvaluationModel>, CancellationToken>((command, _) => sent = (SaveAssignmentEvaluationCommand)command)
            .ReturnsAsync(new AssignmentEvaluationModel());
        var ticketId = Guid.NewGuid();

        await AssertOkResponse(await CreatePutRequest(EvaluationPath(ticketId), Body()).WithPermission(PermissionConstants.EditCandidates).SendAsync(_client));

        Assert.Equal(ticketId, sent!.TicketId);
        Assert.Equal((4, true, "Good"), (sent.Model.Rating, sent.Model.WouldRehire, sent.Model.Note));
    }

    [Fact]
    public async Task UpdateAssignmentEvaluation_WithViewCandidatesOnly_ReturnsForbidden_AndSendsNothing()
    {
        await AssertForbiddenResponse(await CreatePutRequest(EvaluationPath(Guid.NewGuid()), Body()).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));
        _mediator.Verify(x => x.Send(It.IsAny<SaveAssignmentEvaluationCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteClearDoNotReturn_WithManageDoNotReturn_ReturnsOk_AndSendsTheIdsAndTheReason()
    {
        ClearDoNotReturnAssignmentEvaluationCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<ClearDoNotReturnAssignmentEvaluationCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<AssignmentEvaluationModel>, CancellationToken>((command, _) => sent = (ClearDoNotReturnAssignmentEvaluationCommand)command)
            .ReturnsAsync(new AssignmentEvaluationModel());
        var ticketId = Guid.NewGuid();
        var evaluationId = Guid.NewGuid();

        await AssertOkResponse(await CreatePostRequest(EvaluationPath(ticketId).Add(evaluationId).Add(TicketController.ClearDoNotReturnPath), new ClearDoNotReturnModel { Reason = "Facility changed its mind" })
            .WithPermission(PermissionConstants.ManageDoNotReturn).SendAsync(_client));

        Assert.Equal((ticketId, evaluationId, "Facility changed its mind"), (sent!.TicketId, sent.EvaluationId, sent.Model.Reason));
    }

    [Theory]
    [InlineData(PermissionConstants.EditCandidates)]
    [InlineData(PermissionConstants.ManageClients)]
    public async Task ExecuteClearDoNotReturn_WithoutManageDoNotReturn_ReturnsForbidden_AndSendsNothing(PermissionConstants permission)
    {
        await AssertForbiddenResponse(await CreatePostRequest(EvaluationPath(Guid.NewGuid()).Add(Guid.NewGuid()).Add(TicketController.ClearDoNotReturnPath), new ClearDoNotReturnModel { Reason = "Nope" })
            .WithPermission(permission).SendAsync(_client));
        _mediator.Verify(x => x.Send(It.IsAny<ClearDoNotReturnAssignmentEvaluationCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetEvaluationSummary_WithViewCandidates_ReturnsOk_AndAsksForThatCandidate()
    {
        var sent = new List<GetCandidateSummaryAssignmentEvaluationQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetCandidateSummaryAssignmentEvaluationQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<CandidateEvaluationSummaryModel>, CancellationToken>((query, _) => sent.Add((GetCandidateSummaryAssignmentEvaluationQuery)query))
            .ReturnsAsync(new CandidateEvaluationSummaryModel());
        var candidateId = Guid.NewGuid();

        await AssertOkResponse(await CreateGetRequest(SummaryPath(candidateId)).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));
        await AssertForbiddenResponse(await CreateGetRequest(SummaryPath(candidateId)).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        Assert.Equal(candidateId, Assert.Single(sent).CandidateId);
    }
}
