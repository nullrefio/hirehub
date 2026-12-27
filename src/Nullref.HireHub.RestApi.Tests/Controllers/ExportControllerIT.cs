using System.Net;
using MediatR;
using Moq;
using Nullref.HireHub.Services.Core.Features.Export.Models;
using Nullref.HireHub.Services.Core.Features.Export.Queries;
using Nullref.HireHub.Services.Core.Features.Ticket.Models;

namespace Nullref.HireHub.RestApi.Tests.Controllers;

/// <summary>
/// Chunk 59c: the four CSV export routes (<c>tickets/grid/export</c>, <c>candidates/export</c>, <c>submittals/export</c>, <c>analytics/export</c>). The mediator is mocked: these check the route (not shadowed by an id route), the permission of the screen
/// each one exports, that every filter reaches the service, and that the answer is a <c>text/csv</c> download with the attachment name, no caching and no sniffing.
/// </summary>
public class ExportControllerIT : IntegrationTestBase
{
    public ExportControllerIT(CustomWebApplicationFactory factory, ITestOutputHelper outputHelper)
        : base(factory, outputHelper)
    {
    }

    private static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];

    private static CsvFileModel File(string name) => new() { Content = [.. Bom, .. "A,B\r\n1,2\r\n"u8.ToArray()], FileName = name, RowCount = 1 };

    private List<T> Mock<T>(string fileName) where T : class, IRequest<CsvFileModel>
    {
        var sent = new List<T>();
        _mediator.Setup(x => x.Send(It.IsAny<T>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<CsvFileModel>, CancellationToken>((query, _) => sent.Add((T)query))
            .ReturnsAsync(File(fileName));
        return sent;
    }

    private static async Task AssertCsv(HttpResponseMessage response, string fileName)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
        Assert.Equal(fileName, response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        Assert.Contains("nosniff", response.Headers.GetValues("X-Content-Type-Options"));
        Assert.Equal(Bom, (await response.Content.ReadAsByteArrayAsync()).Take(3).ToArray());
    }

    // ---- grid

    [Fact]
    public async Task GridExport_WithViewKanbanBoard_IsACsvDownload_AndPassesTheFiltersAndColumnsOn()
    {
        var sent = Mock<GetGridExportQuery>("pipeline-grid-2026-10-09.csv");
        var viewId = Guid.NewGuid();
        var assignee = Guid.NewGuid();

        var response = await CreateGetRequest($"{BaseUrl().Add(TicketController.ControllerMainPath).Add(TicketController.GridExportPath)}?SavedViewId={viewId}&AssigneeIds={assignee}&Chip=PastTarget&Order=stage:desc&Search=ann&Columns=candidate,stage")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertCsv(response, "pipeline-grid-2026-10-09.csv");
        var query = Assert.Single(sent).Query;
        Assert.Equal(viewId, query.SavedViewId);
        Assert.Equal([assignee], query.AssigneeIds);
        Assert.Equal(TicketGridChipConstants.PastTarget, query.Chip);
        Assert.Equal("stage:desc", query.Order);
        Assert.Equal("ann", query.Search);
        Assert.Equal("candidate,stage", query.Columns);
    }

    [Fact]
    public async Task GridExport_WithWrongPermission_IsForbidden_AndUnauthenticatedIsUnauthorized()
    {
        var url = BaseUrl().Add(TicketController.ControllerMainPath).Add(TicketController.GridExportPath);

        await AssertForbiddenResponse(await CreateGetRequest(url).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(url).WithInvalidAuthorizationHeader().SendAsync(_client));
        _mediator.Verify(x => x.Send(It.IsAny<GetGridExportQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---- candidates

    [Fact]
    public async Task CandidatesExport_WithViewCandidates_IsACsvDownload_AndNotTakenForACandidateId()
    {
        var sent = Mock<GetCandidatesExportQuery>("candidates-2026-10-09.csv");

        var response = await CreateGetRequest($"{BaseUrl().Add(CandidateController.ControllerMainPath).Add(CandidateController.ExportPath)}?Search=ada&InTalentPoolOnly=true&LicensedIn=TX,CA")
            .WithPermission(PermissionConstants.ViewCandidates)
            .SendAsync(_client);

        await AssertCsv(response, "candidates-2026-10-09.csv");
        var query = Assert.Single(sent).Query;
        Assert.Equal("ada", query.Search);
        Assert.True(query.InTalentPoolOnly);
        Assert.Equal("TX,CA", query.LicensedIn);
    }

    [Fact]
    public async Task CandidatesExport_WithWrongPermission_IsForbidden_AndUnauthenticatedIsUnauthorized()
    {
        var url = BaseUrl().Add(CandidateController.ControllerMainPath).Add(CandidateController.ExportPath);

        await AssertForbiddenResponse(await CreateGetRequest(url).WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(url).WithInvalidAuthorizationHeader().SendAsync(_client));
        _mediator.Verify(x => x.Send(It.IsAny<GetCandidatesExportQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---- submittals

    [Fact]
    public async Task SubmittalsExport_WithViewKanbanBoard_IsACsvDownload_AndPassesTheFiltersOn()
    {
        var sent = Mock<GetSubmittalsExportQuery>("submittals-2026-10-09.csv");
        var clientId = Guid.NewGuid();

        var response = await CreateGetRequest($"{BaseUrl().Add(SubmittalController.ControllerMainPath).Add(SubmittalController.ExportPath)}?mine=true&noReply=true&status=Sent&clientId={clientId}&search=ortiz")
            .WithPermission(PermissionConstants.ViewKanbanBoard)
            .SendAsync(_client);

        await AssertCsv(response, "submittals-2026-10-09.csv");
        var query = Assert.Single(sent).Query;
        Assert.True(query.Mine);
        Assert.True(query.NoReply);
        Assert.Equal(SubmittalStatusConstants.Sent, query.Status);
        Assert.Equal(clientId, query.ClientId);
        Assert.Equal("ortiz", query.Search);
    }

    [Fact]
    public async Task SubmittalsExport_WithWrongPermission_IsForbidden_AndUnauthenticatedIsUnauthorized()
    {
        var url = BaseUrl().Add(SubmittalController.ControllerMainPath).Add(SubmittalController.ExportPath);

        await AssertForbiddenResponse(await CreateGetRequest(url).WithPermission(PermissionConstants.ViewAnalytics).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(url).WithInvalidAuthorizationHeader().SendAsync(_client));
        _mediator.Verify(x => x.Send(It.IsAny<GetSubmittalsExportQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // ---- analytics

    [Fact]
    public async Task ReportExport_WithViewAnalytics_IsACsvDownload_AndPassesTheReportAndItsFiltersOn()
    {
        var sent = Mock<GetReportExportQuery>("stage-durations-2026-10-09.csv");
        var job = Guid.NewGuid();
        var stage = Guid.NewGuid();

        var response = await CreateGetRequest($"{BaseUrl().Add(AnalyticsController.ControllerMainPath).Add(AnalyticsController.ExportPath)}?report=stage-durations&jobId={job}&stageId={stage}&from=2026-09-01&to=2026-09-30&specialty=ICU&groupBy=specialty,state")
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertCsv(response, "stage-durations-2026-10-09.csv");
        var query = Assert.Single(sent).Query;
        Assert.Equal("stage-durations", query.Report);
        Assert.Equal((job, stage), (query.JobId!.Value, query.StageId!.Value));
        Assert.Equal(new DateTime(2026, 9, 1), query.From?.Date);
        Assert.Equal(new DateTime(2026, 9, 30), query.To?.Date);
        Assert.Equal("ICU", query.Specialty);
        Assert.Equal("specialty,state", query.GroupBy);
    }

    [Fact]
    public async Task ReportExport_TheClientScorecard_PassesTheClientId()
    {
        var sent = Mock<GetReportExportQuery>("client-scorecard-2026-10-29.csv");
        var client = Guid.NewGuid();

        var response = await CreateGetRequest($"{BaseUrl().Add(AnalyticsController.ControllerMainPath).Add(AnalyticsController.ExportPath)}?report=client-scorecard&clientId={client}&from=2026-08-01&to=2026-10-29")
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        await AssertCsv(response, "client-scorecard-2026-10-29.csv");
        var query = Assert.Single(sent).Query;
        Assert.Equal("client-scorecard", query.Report);
        Assert.Equal(client, query.ClientId);
        Assert.Equal(new DateTime(2026, 8, 1), query.From?.Date);
    }

    [Fact]
    public async Task ReportExport_WithWrongPermission_IsForbidden_AndUnauthenticatedIsUnauthorized()
    {
        var url = $"{BaseUrl().Add(AnalyticsController.ControllerMainPath).Add(AnalyticsController.ExportPath)}?report=funnel";

        await AssertForbiddenResponse(await CreateGetRequest(url).WithPermission(PermissionConstants.ViewKanbanBoard).SendAsync(_client));
        await AssertUnauthorizedResponse(await CreateGetRequest(url).WithInvalidAuthorizationHeader().SendAsync(_client));
        _mediator.Verify(x => x.Send(It.IsAny<GetReportExportQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ReportExport_TheTooLargeError_IsA422WithItsCode()
    {
        _mediator.Setup(x => x.Send(It.IsAny<GetReportExportQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Nullref.HireHub.Services.Models.CodedUnprocessableException("export_too_large", "Too many rows."));

        var response = await CreateGetRequest($"{BaseUrl().Add(AnalyticsController.ControllerMainPath).Add(AnalyticsController.ExportPath)}?report=funnel")
            .WithPermission(PermissionConstants.ViewAnalytics)
            .SendAsync(_client);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("export_too_large", await response.Content.ReadAsStringAsync());
    }
}
