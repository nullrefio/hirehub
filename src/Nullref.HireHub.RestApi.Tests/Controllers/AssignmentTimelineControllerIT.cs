using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.Assignment.Models;
using Nullref.HireHub.Services.Core.Features.Assignment.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 54b: <c>GET assignments/timeline</c> needs ViewCandidates; the window, recruiter and facility in the query string reach the service.</summary>
public class AssignmentTimelineControllerIT : IntegrationTestBase
{
    public AssignmentTimelineControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static TestUrl TimelinePath => BaseUrl().Add(AssignmentController.ControllerMainPath).Add(AssignmentController.TimelinePath);

    [Fact]
    public async Task GetTimeline_WithViewCandidates_ReturnsOk_AndPassesNoFiltersByDefault()
    {
        var sent = new List<GetAssignmentTimelineQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetAssignmentTimelineQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<AssignmentTimelineModel>, CancellationToken>((query, _) => sent.Add((GetAssignmentTimelineQuery)query))
            .ReturnsAsync(new AssignmentTimelineModel());

        var response = await CreateGetRequest(TimelinePath)
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent);
        Assert.Null(query.From);
        Assert.Null(query.To);
        Assert.Null(query.RecruiterUserId);
        Assert.Equal(string.Empty, query.Facility);
    }

    [Fact]
    public async Task GetTimeline_PassesTheWindowTheRecruiterAndTheFacilityOn()
    {
        var sent = new List<GetAssignmentTimelineQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetAssignmentTimelineQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<AssignmentTimelineModel>, CancellationToken>((query, _) => sent.Add((GetAssignmentTimelineQuery)query))
            .ReturnsAsync(new AssignmentTimelineModel());
        var recruiter = Guid.NewGuid();

        await AssertOkResponse(await CreateGetRequest($"{TimelinePath}?from=2026-10-01&to=2027-03-31&recruiterUserId={recruiter}&facility=Cedar%20Grove")
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal(new DateOnly(2026, 10, 1), query.From);
        Assert.Equal(new DateOnly(2027, 3, 31), query.To);
        Assert.Equal(recruiter, query.RecruiterUserId);
        Assert.Equal("Cedar Grove", query.Facility);
    }

    [Fact]
    public async Task GetTimeline_WithWrongPermission_ReturnsForbidden()
    {
        var response = await CreateGetRequest(TimelinePath)
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<GetAssignmentTimelineQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetTimeline_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest(TimelinePath)
            .WithInvalidAuthorizationHeader()
            .SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }
}
