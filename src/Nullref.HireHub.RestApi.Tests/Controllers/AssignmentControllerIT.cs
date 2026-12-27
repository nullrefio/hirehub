using MediatR;
using Moq;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Commands;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 54a: the assignment routes on the ticket and the candidate. Reads need ViewCandidates; every change needs EditCandidates (tenant-wide, like Block) and the body and ticket id reach the service.</summary>
public class AssignmentControllerIT : IntegrationTestBase
{
    public AssignmentControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl TicketPath => BaseUrl().Add(TicketController.ControllerMainPath);

    private static TestUrl CandidatePath => BaseUrl().Add(CandidateController.ControllerMainPath);

    // ---- GET tickets/{id}/assignment

    [Fact]
    public async Task GetAssignment_WithViewCandidates_ReturnsOk_AndAsksForThatTicket()
    {
        var sent = new List<GetForTicketAssignmentQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetForTicketAssignmentQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<TicketAssignmentModel>, CancellationToken>((query, _) => sent.Add((GetForTicketAssignmentQuery)query))
            .ReturnsAsync(new TicketAssignmentModel());
        var ticketId = Guid.NewGuid();

        var response = await CreateGetRequest(TicketPath.Add(ticketId).Add(TicketController.AssignmentPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(ticketId, Assert.Single(sent).TicketId);
    }

    [Fact]
    public async Task GetAssignment_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(TicketPath.Add(Guid.NewGuid()).Add(TicketController.AssignmentPath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<GetForTicketAssignmentQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetAssignment_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(TicketPath.Add(Guid.NewGuid()).Add(TicketController.AssignmentPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetAssignment_ForATicketTheCallerCannotSee_IsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetForTicketAssignmentQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException("ticket not found"));

        var response = await CreateGetRequest(TicketPath.Add(Guid.NewGuid()).Add(TicketController.AssignmentPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    // ---- the changes

    [Fact]
    public async Task Create_WithEditCandidates_ReturnsOk_AndSendsTheCommandWithTheTicketAndTheDates()
    {
        CreateAssignmentCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<CreateAssignmentCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<AssignmentModel>, CancellationToken>((command, _) => sent = (CreateAssignmentCommand)command)
            .ReturnsAsync(new AssignmentModel());
        var ticketId = Guid.NewGuid();

        var response = await CreatePostRequest(TicketPath.Add(ticketId).Add(TicketController.AssignmentPath),
                new CreateAssignmentModel { Facility = "Cedar Grove", StartDate = new DateOnly(2026, 10, 6), EndDate = new DateOnly(2027, 1, 4) })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.NotNull(sent);
        Assert.Equal(ticketId, sent!.TicketId);
        Assert.Equal(new DateOnly(2027, 1, 4), sent.Model.EndDate);
    }

    [Fact]
    public async Task Update_WithEditCandidates_ReturnsOk()
    {
        UpdateAssignmentCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<UpdateAssignmentCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<AssignmentModel>, CancellationToken>((command, _) => sent = (UpdateAssignmentCommand)command)
            .ReturnsAsync(new AssignmentModel());
        var ticketId = Guid.NewGuid();

        var response = await CreatePutRequest(TicketPath.Add(ticketId).Add(TicketController.AssignmentPath), new UpdateAssignmentModel { StartDate = new DateOnly(2026, 10, 6) })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(ticketId, sent!.TicketId);
    }

    [Fact]
    public async Task Extend_WithEditCandidates_ReturnsOk_AndSendsTheNewEndDate()
    {
        ExtendAssignmentCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<ExtendAssignmentCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<AssignmentModel>, CancellationToken>((command, _) => sent = (ExtendAssignmentCommand)command)
            .ReturnsAsync(new AssignmentModel());

        var response = await CreatePostRequest(TicketPath.Add(Guid.NewGuid()).Add(TicketController.AssignmentPath).Add(TicketController.ExtendPath),
                new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 2, 1), Note = "Unit asked for four more weeks" })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(new DateOnly(2027, 2, 1), sent!.Model.NewEndDate);
    }

    [Fact]
    public async Task EndEarly_WithEditCandidates_ReturnsOk_AndSendsTheReason()
    {
        EndEarlyAssignmentCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<EndEarlyAssignmentCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<AssignmentModel>, CancellationToken>((command, _) => sent = (EndEarlyAssignmentCommand)command)
            .ReturnsAsync(new AssignmentModel());
        var reasonId = Guid.NewGuid();

        var response = await CreatePostRequest(TicketPath.Add(Guid.NewGuid()).Add(TicketController.AssignmentPath).Add(TicketController.EndEarlyPath),
                new EndAssignmentEarlyModel { LastDay = new DateOnly(2026, 11, 20), Reason = "Facility census dropped", CancelledBy = AssignmentCancelledByConstants.Facility, CancellationReasonId = reasonId })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal("Facility census dropped", sent!.Model.Reason);
        Assert.Equal((AssignmentCancelledByConstants.Facility, reasonId), (sent.Model.CancelledBy, sent.Model.CancellationReasonId));
    }

    [Fact]
    public async Task Cancel_WithEditCandidates_ReturnsOk()
    {
        CancelAssignmentCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<CancelAssignmentCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<AssignmentModel>, CancellationToken>((command, _) => sent = (CancelAssignmentCommand)command)
            .ReturnsAsync(new AssignmentModel());
        var ticketId = Guid.NewGuid();

        var response = await CreatePostRequest(TicketPath.Add(ticketId).Add(TicketController.AssignmentPath).Add(TicketController.CancelPath), new CancelAssignmentModel { Reason = "Candidate withdrew", CancelledBy = AssignmentCancelledByConstants.Clinician, CancellationReasonId = Guid.NewGuid() })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(ticketId, sent!.TicketId);
        Assert.Equal(AssignmentCancelledByConstants.Clinician, sent.Model.CancelledBy);
    }

    [Theory]
    [InlineData(TicketController.CancelPath)]
    [InlineData(TicketController.EndEarlyPath)]
    public async Task CancelAndEndEarly_WithoutWhoOrReason_Is400_AndSendsNothing(string path)
    {
        var ticket = TicketPath.Add(Guid.NewGuid()).Add(TicketController.AssignmentPath).Add(path);

        var response = await CreatePostRequest(ticket, new { LastDay = "2026-11-20", Reason = "Facility census dropped" })
            .WithPermission(PermissionConstants.EditCandidates)
            .SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
        _mediator.Verify(x => x.Send(It.IsAny<IRequest<AssignmentModel>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task EveryChange_WithViewCandidatesOnly_ReturnsForbidden_AndSendsNothing()
    {
        var ticket = TicketPath.Add(Guid.NewGuid()).Add(TicketController.AssignmentPath);

        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await CreatePostRequest(ticket, new CreateAssignmentModel { StartDate = new DateOnly(2026, 10, 6), EndDate = new DateOnly(2027, 1, 4) }).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await CreatePutRequest(ticket, new UpdateAssignmentModel { StartDate = new DateOnly(2026, 10, 6) }).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await CreatePostRequest($"{ticket}/{TicketController.ExtendPath}", new ExtendAssignmentModel { NewEndDate = new DateOnly(2027, 2, 1) }).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await CreatePostRequest($"{ticket}/{TicketController.EndEarlyPath}", new EndAssignmentEarlyModel { LastDay = new DateOnly(2026, 11, 20), Reason = "Census", CancelledBy = AssignmentCancelledByConstants.Facility, CancellationReasonId = Guid.NewGuid() }).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await CreatePostRequest($"{ticket}/{TicketController.CancelPath}", new CancelAssignmentModel { CancelledBy = AssignmentCancelledByConstants.Facility, CancellationReasonId = Guid.NewGuid() }).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client)).StatusCode);
        _mediator.Verify(x => x.Send(It.IsAny<IRequest<AssignmentModel>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---- GET candidates/{id}/assignments

    [Fact]
    public async Task GetCandidateAssignments_WithViewCandidates_ReturnsOk_AndAsksForThatCandidate()
    {
        var sent = new List<ListForCandidateAssignmentQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListForCandidateAssignmentQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ListItemsModel<AssignmentModel>>, CancellationToken>((query, _) => sent.Add((ListForCandidateAssignmentQuery)query))
            .ReturnsAsync(new ListItemsModel<AssignmentModel>());
        var candidateId = Guid.NewGuid();

        var response = await CreateGetRequest(CandidatePath.Add(candidateId).Add(CandidateController.AssignmentsPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(candidateId, Assert.Single(sent).CandidateId);
    }

    [Fact]
    public async Task GetCandidateAssignments_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(CandidatePath.Add(Guid.NewGuid()).Add(CandidateController.AssignmentsPath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
    }

    // ---- GET assignments/clear-to-start (Chunk 64b)

    private static TestUrl ClearToStartPath => BaseUrl().Add(AssignmentController.ControllerMainPath).Add(AssignmentController.ClearToStartPath);

    [Fact]
    public async Task GetClearToStart_WithViewCandidates_ReturnsOk_AndDefaultsToFourteenDays()
    {
        var sent = new List<ListClearToStartQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListClearToStartQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ClearToStartModel>, CancellationToken>((query, _) => sent.Add((ListClearToStartQuery)query))
            .ReturnsAsync(new ClearToStartModel { RatesHidden = true });

        var response = await CreateGetRequest(ClearToStartPath).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(14, Assert.Single(sent).Days);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"ratesHidden\":true", body);
        Assert.Contains("\"totalGpAtRisk\":null", body);
    }

    [Fact]
    public async Task GetClearToStart_PassesTheLookAheadOn()
    {
        var sent = new List<ListClearToStartQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListClearToStartQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ClearToStartModel>, CancellationToken>((query, _) => sent.Add((ListClearToStartQuery)query))
            .ReturnsAsync(new ClearToStartModel());

        await AssertOkResponse(await CreateGetRequest($"{ClearToStartPath}?days=45").WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client));

        Assert.Equal(45, Assert.Single(sent).Days);
    }

    [Fact]
    public async Task GetClearToStart_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(ClearToStartPath).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<ListClearToStartQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetClearToStart_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(ClearToStartPath).WithInvalidAuthorizationHeader().SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetClearToStart_ABadLookAhead_IsUnprocessable_WithTheCode()
    {
        _mediator.Setup(x => x.Send(It.IsAny<ListClearToStartQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Nullref.HireHub.Services.Models.CodedUnprocessableException("invalid_days", "The look-ahead is between 1 and 60 days."));

        var response = await CreateGetRequest($"{ClearToStartPath}?days=0").WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("invalid_days", await response.Content.ReadAsStringAsync());
    }
}
