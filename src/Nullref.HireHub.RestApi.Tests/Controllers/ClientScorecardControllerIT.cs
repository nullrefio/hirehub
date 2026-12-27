using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.Analytics.Queries;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>Chunk 65a: <c>GET clients/{id}/scorecard</c> (ViewAnalytics). The mediator is mocked: these check the route (not shadowed by the summary or id routes), the permission, model binding of <c>from</c>/<c>to</c>, the trailing-90-day default and the JSON shape the Angular client is generated from.</summary>
public class ClientScorecardControllerIT : IntegrationTestBase
{
    public ClientScorecardControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static string Url(Guid id, string? from = null, string? to = null)
        => $"{BaseUrl().Add(ClientController.ControllerMainPath).Add(id).Add(ClientController.ScorecardPath)}?x=1{(from == null ? "" : $"&from={from}")}{(to == null ? "" : $"&to={to}")}";

    [Fact]
    public async Task GetScorecard_WithViewAnalytics_ReturnsOk_AndPassesTheClientAndTheRange()
    {
        var sent = new List<GetClientScorecardAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetClientScorecardAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ClientScorecardReportModel>, CancellationToken>((query, _) => sent.Add((GetClientScorecardAnalyticsQuery)query))
            .ReturnsAsync(new ClientScorecardReportModel
            {
                MinimumSampleSize = 5, CanViewRates = false, TrendWeekEnds = [new DateOnly(2026, 3, 29)],
                Client = new ClientScorecardModel
                {
                    Name = "Cedar Grove",
                    Figures = [new ClientScorecardFigureModel { Figure = ClientScorecardFigureConstants.GpPerHour, IsMoney = true, Value = null, SampleSize = 0, Trend = [null, 1.5m] }],
                },
            });
        var id = Guid.NewGuid();

        var response = await CreateGetRequest(Url(id, "2026-03-01", "2026-03-31")).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client);

        await AssertOkResponse(response);
        var query = Assert.Single(sent);
        Assert.Equal((id, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)), (query.ClientId, query.From, query.To));
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"figure\":\"GpPerHour\"", json);
        Assert.Contains("\"trend\":[null,1.5]", json);
        Assert.Contains("\"canViewRates\":false", json);
        Assert.Contains("\"trendWeekEnds\":[\"2026-03-29\"]", json);
    }

    [Fact]
    public async Task GetScorecard_WithoutDates_DefaultsToTheTrailing90DaysEndingToday()
    {
        var sent = new List<GetClientScorecardAnalyticsQuery>();
        _mediator.Setup(x => x.Send(It.IsAny<GetClientScorecardAnalyticsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ClientScorecardReportModel>, CancellationToken>((query, _) => sent.Add((GetClientScorecardAnalyticsQuery)query))
            .ReturnsAsync(new ClientScorecardReportModel());

        await AssertOkResponse(await CreateGetRequest(Url(Guid.NewGuid())).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));

        var query = Assert.Single(sent);
        Assert.Equal(90, query.To.DayNumber - query.From.DayNumber + 1);
        Assert.InRange(query.To.DayNumber - DateOnly.FromDateTime(DateTime.UtcNow).DayNumber, -1, 1);
    }

    [Fact]
    public async Task GetScorecard_WithoutViewAnalytics_IsForbidden_AndUnauthenticatedIsUnauthorized()
    {
        await AssertForbiddenResponse(await CreateGetRequest(Url(Guid.NewGuid())).WithPermission(PermissionConstants.ViewRates).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(Url(Guid.NewGuid())).WithInvalidAuthorizationHeader().SendAsync(_client));

        _mediator.Verify(x => x.Send(It.IsAny<GetClientScorecardAnalyticsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
