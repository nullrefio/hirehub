using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.Calendar.Models;
using Nullref.HireHub.Services.Core.Features.Calendar.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 61: <c>GET calendar</c> and <c>GET calendar/unscheduled</c>. The mediator is mocked: these check the routes, the job-scoped ViewKanbanBoard gate and that every parameter reaches the service.</summary>
public class CalendarControllerIT : IntegrationTestBase
{
    public CalendarControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private string Path(string? tail = null) => tail == null ? BaseUrl().Add(CalendarController.ControllerMainPath) : $"{BaseUrl().Add(CalendarController.ControllerMainPath)}/{tail}";

    [Fact]
    public async Task GetEvents_PassesEveryParameterOn()
    {
        GetEventsCalendarQuery? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<GetEventsCalendarQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<CalendarModel>, CancellationToken>((query, _) => sent = (GetEventsCalendarQuery)query)
            .ReturnsAsync(new CalendarModel());

        var response = await CreateGetRequest($"{Path()}?from=2026-10-01&to=2026-10-31&types=Interview,Submittal&mine=true&timeZone=America/Chicago")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertOkResponse(response);
        Assert.NotNull(sent);
        Assert.Equal(new DateOnly(2026, 10, 1), sent!.From);
        Assert.Equal(new DateOnly(2026, 10, 31), sent.To);
        Assert.Equal("Interview,Submittal", sent.Types);
        Assert.True(sent.Mine);
        Assert.Equal("America/Chicago", sent.TimeZone);
    }

    [Fact]
    public async Task GetEvents_WithOnlyTheDates_MeansEveryTypeForEveryone()
    {
        GetEventsCalendarQuery? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<GetEventsCalendarQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<CalendarModel>, CancellationToken>((query, _) => sent = (GetEventsCalendarQuery)query)
            .ReturnsAsync(new CalendarModel());

        var response = await CreateGetRequest($"{Path()}?from=2026-10-01&to=2026-10-07").WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client);

        await AssertOkResponse(response);
        Assert.Equal(string.Empty, sent!.Types);
        Assert.False(sent.Mine);
        Assert.Equal(string.Empty, sent.TimeZone);
    }

    [Fact]
    public async Task GetEvents_WithoutDates_IsNotOk()
    {
        var response = await CreateGetRequest(Path()).WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client);

        Assert.False(response.IsSuccessStatusCode);
    }

    [Fact]
    public async Task GetEvents_ARangeTheServiceRefuses_IsUnprocessable()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetEventsCalendarQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Nullref.HireHub.Services.Models.CodedUnprocessableException("range_too_large", "The range can be at most 62 days long."));

        var response = await CreateGetRequest($"{Path()}?from=2026-01-01&to=2026-12-31").WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client);

        Assert.Equal(System.Net.HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("range_too_large", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GetUnscheduled_PassesMineOn()
    {
        GetUnscheduledCalendarQuery? sent = null;
        _mediator.Setup(x => x.Send(It.IsAny<GetUnscheduledCalendarQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<UnscheduledInterviewsModel>, CancellationToken>((query, _) => sent = (GetUnscheduledCalendarQuery)query)
            .ReturnsAsync(new UnscheduledInterviewsModel());

        var response = await CreateGetRequest($"{Path(CalendarController.UnscheduledPath)}?mine=true").WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client);

        await AssertOkResponse(response);
        Assert.True(sent!.Mine);
    }

    [Theory]
    [InlineData("?from=2026-10-01&to=2026-10-07")]
    [InlineData("/unscheduled")]
    public async Task Reading_WithoutViewKanbanBoard_ReturnsForbidden(string tail)
    {
        var response = await CreateGetRequest($"{Path()}{tail}").WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);

        await AssertForbiddenResponse(response);
        _mediator.Verify(x => x.Send(It.IsAny<GetEventsCalendarQuery>(), It.IsAny<CancellationToken>()), Times.Never);
        _mediator.Verify(x => x.Send(It.IsAny<GetUnscheduledCalendarQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Reading_Unauthenticated_ReturnsUnauthorized()
    {
        var response = await CreateGetRequest($"{Path()}?from=2026-10-01&to=2026-10-07").WithInvalidAuthorizationHeader().SendAsync(_client);

        await AssertUnauthorizedResponse(response);
    }
}
