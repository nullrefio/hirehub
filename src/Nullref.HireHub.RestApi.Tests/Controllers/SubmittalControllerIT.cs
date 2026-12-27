using MediatR;
using Moq;
using Nullref.Common.ModelBases.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Commands;
using Nullref.HireHub.Services.Core.Features.Submittal.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 58a: the submittal routes on the ticket. Reading needs ViewCandidates; recording and answering need MoveTicketStage, and the ticket, submittal id and body reach the service.</summary>
public class SubmittalControllerIT : IntegrationTestBase
{
    public SubmittalControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl TicketPath => BaseUrl().Add(TicketController.ControllerMainPath);

    [Fact]
    public async Task GetSubmittals_WithViewCandidates_ReturnsOk_AndAsksForThatTicket()
    {
        var sent = new List<ListForTicketSubmittalQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<ListForTicketSubmittalQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<TicketSubmittalsModel>, CancellationToken>((query, _) => sent.Add((ListForTicketSubmittalQuery)query))
            .ReturnsAsync(Fake.Of<TicketSubmittalsModel>());
        var ticketId = Guid.NewGuid();

        var response = await CreateGetRequest(TicketPath.Add(ticketId).Add(TicketController.SubmittalsPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(ticketId, Assert.Single(sent).TicketId);
    }

    [Fact]
    public async Task GetSubmittals_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(TicketPath.Add(Guid.NewGuid()).Add(TicketController.SubmittalsPath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<ListForTicketSubmittalQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetSubmittals_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(TicketPath.Add(Guid.NewGuid()).Add(TicketController.SubmittalsPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetSubmittals_ForATicketTheCallerCannotSee_IsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<ListForTicketSubmittalQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException("ticket not found"));

        var response = await CreateGetRequest(TicketPath.Add(Guid.NewGuid()).Add(TicketController.SubmittalsPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task GetSubmittalDuplicates_WithViewCandidates_ReturnsOk_AndAsksForThatTicket()
    {
        var sent = new List<CheckDuplicatesSubmittalQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<CheckDuplicatesSubmittalQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<SubmittalDuplicateCheckModel>, CancellationToken>((query, _) => sent.Add((CheckDuplicatesSubmittalQuery)query))
            .ReturnsAsync(Fake.Of<SubmittalDuplicateCheckModel>());
        var ticketId = Guid.NewGuid();

        var response = await CreateGetRequest(TicketPath.Add(ticketId).Add(TicketController.SubmittalsPath).Add(TicketController.DuplicatesPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(ticketId, Assert.Single(sent).TicketId);
    }

    [Fact]
    public async Task GetSubmittalDuplicates_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(TicketPath.Add(Guid.NewGuid()).Add(TicketController.SubmittalsPath).Add(TicketController.DuplicatesPath))
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<CheckDuplicatesSubmittalQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetSubmittalDuplicates_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(TicketPath.Add(Guid.NewGuid()).Add(TicketController.SubmittalsPath).Add(TicketController.DuplicatesPath))
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }

    [Fact]
    public async Task GetSubmittalDuplicates_ForATicketTheCallerCannotSee_IsNotFound()
    {
        _mediator.Setup(x => x.Send(It.IsAny<CheckDuplicatesSubmittalQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException("ticket not found"));

        var response = await CreateGetRequest(TicketPath.Add(Guid.NewGuid()).Add(TicketController.SubmittalsPath).Add(TicketController.DuplicatesPath))
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertNotFoundResponse(response);
    }

    [Fact]
    public async Task Create_WithMoveTicketStage_ReturnsOk_AndSendsTheCommandWithTheTicketAndTheDetails()
    {
        CreateSubmittalCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<CreateSubmittalCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<SubmittalModel>, CancellationToken>((command, _) => sent = (CreateSubmittalCommand)command)
            .ReturnsAsync(Fake.Of<SubmittalModel>());
        var ticketId = Guid.NewGuid();
        var contactId = Guid.NewGuid();

        var response = await CreatePostRequest(TicketPath.Add(ticketId).Add(TicketController.SubmittalsPath), new SubmittalDetailsModel { ClientContactId = contactId, Note = "Strong ICU background" })
            .WithPermission(PermissionConstants.MoveTicketStage)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.NotNull(sent);
        Assert.Equal(ticketId, sent!.TicketId);
        Assert.Equal(contactId, sent.Model.ClientContactId);
    }

    [Fact]
    public async Task UpdateStatus_WithMoveTicketStage_ReturnsOk_AndSendsTheCommand()
    {
        UpdateStatusSubmittalCommand? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<UpdateStatusSubmittalCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<SubmittalModel>, CancellationToken>((command, _) => sent = (UpdateStatusSubmittalCommand)command)
            .ReturnsAsync(Fake.Of<SubmittalModel>());
        var ticketId = Guid.NewGuid();
        var submittalId = Guid.NewGuid();

        var response = await CreatePutRequest(TicketPath.Add(ticketId).Add(TicketController.SubmittalsPath).Add(submittalId).Add(TicketController.StatusPath),
                new UpdateSubmittalStatusModel { Status = SubmittalStatusConstants.InterviewRequested, ResponseNote = "Wed 10am" })
            .WithPermission(PermissionConstants.MoveTicketStage)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.NotNull(sent);
        Assert.Equal(ticketId, sent!.TicketId);
        Assert.Equal(submittalId, sent.SubmittalId);
        Assert.Equal(SubmittalStatusConstants.InterviewRequested, sent.Model.Status);
    }

    [Fact]
    public async Task TheChanges_WithOnlyViewCandidates_AreForbidden()
    {
        var ticket = TicketPath.Add(Guid.NewGuid()).Add(TicketController.SubmittalsPath);

        Assert.Equal(System.Net.HttpStatusCode.Forbidden, (await CreatePostRequest(ticket, new SubmittalDetailsModel()).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client)).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden,
            (await CreatePutRequest(ticket.Add(Guid.NewGuid()).Add(TicketController.StatusPath), new UpdateSubmittalStatusModel { Status = SubmittalStatusConstants.Accepted }).WithPermission(PermissionConstants.ViewCandidates).SendAsync(_client)).StatusCode);
        _mediator.Verify(x => x.Send(It.IsAny<CreateSubmittalCommand>(), It.IsAny<CancellationToken>()), Times.Never);
        _mediator.Verify(x => x.Send(It.IsAny<UpdateStatusSubmittalCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
