using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nullref.HireHub.DataStorage.Domain.Types;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>
/// Chunk 54a against the real IntegrationApi pipeline: GET /assignments is read-only, lists only the placements of the calling client's own applications (another client's, and a recruiter's
/// or the career site's, never appear), derives the status from the dates, filters by status and the change feed, and never carries rates, facility or shift.
/// </summary>
public class AssignmentEndpointTests : IClassFixture<IntegrationApiFactory>
{
    private readonly IntegrationApiFactory _factory;
    private readonly HttpClient _client;

    public AssignmentEndpointTests(IntegrationApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private string NewClient(string slug)
    {
        var clientId = _factory.SeedClient(slug, slug);
        var token = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(token, _factory.TenantId, null, "t", clientId);
        return token;
    }

    private Task<HttpResponseMessage> Send(HttpMethod method, string url, string token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body != null)
            request.Content = new StringContent(body as string ?? JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        return _client.SendAsync(request);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private TenantDataContextType Open() => TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);

    private async Task<JsonElement> OnlyItem(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        return json.GetProperty("items")[0];
    }

    /// <summary>The client pushes a job and a candidate and submits one application; returns the application's ticket id.</summary>
    private async Task<Guid> SubmitApplication(string token, string applicationId, string job = "j-1", string candidate = "c-1")
    {
        var pushedJob = await OnlyItem(await Send(HttpMethod.Post, "api/v1/jobs:batch", token, new { items = new[] { new { externalId = job, title = "Travel RN", status = "Open", postToCareerSite = false } } }));
        Assert.NotEqual("Failed", pushedJob.GetProperty("status").GetString());
        var pushedCandidate = await OnlyItem(await Send(HttpMethod.Post, "api/v1/candidates:batch", token,
            new { items = new[] { new { externalId = candidate, firstName = "Dana", lastName = "Reyes", email = $"{Guid.NewGuid():N}@example.com" } } }));
        Assert.NotEqual("Failed", pushedCandidate.GetProperty("status").GetString());
        var application = await OnlyItem(await Send(HttpMethod.Post, "api/v1/applications:batch", token,
            new { items = new[] { new { externalId = applicationId, candidateExternalId = candidate, jobExternalId = job } } }));
        Assert.Equal("Created", application.GetProperty("status").GetString());
        return application.GetProperty("application").GetProperty("id").GetGuid();
    }

    private void SeedAssignment(Guid ticketId, DateOnly start, DateOnly end, AssignmentStatusConstants? stored = null, int extensions = 0)
    {
        using var tenant = Open();
        var ticket = tenant.Ticket.AsNoTracking().Single(x => x.Id == ticketId);
        var assignment = new TenantEntity.Assignment
        {
            TicketId = ticketId, CandidateId = ticket.CandidateId, JobId = ticket.JobId, StartDate = start, EndDate = end, Status = stored,
            Facility = "Secret Facility", Shift = "Secret Shift", PayRate = 50m, BillRate = 70m, RatePeriod = AssignmentRatePeriodConstants.Hourly, EndReason = "Secret reason",
        };
        for (var i = 0; i < extensions; i++)
            assignment.Extensions.Add(new TenantEntity.AssignmentExtension { PreviousEndDate = end.AddDays(-7 * (i + 1)), NewEndDate = end.AddDays(-7 * i), CreatedByUserId = Guid.NewGuid() });
        tenant.Assignment.Add(assignment);
        tenant.SaveChanges();
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public async Task ListsTheClientsPlacements_WithTheClientsOwnIds_TheDerivedStatusAndTheExtensionCount()
    {
        var token = NewClient("asg-own");
        var ticket = await SubmitApplication(token, "a-1");
        SeedAssignment(ticket, Today.AddDays(-14), Today.AddDays(77), extensions: 1);

        var feed = await Json(await Send(HttpMethod.Get, "api/v1/assignments", token));

        var item = Assert.Single(feed.GetProperty("items").EnumerateArray());
        Assert.Equal("a-1", item.GetProperty("applicationExternalId").GetString());
        Assert.Equal("c-1", item.GetProperty("candidateExternalId").GetString());
        Assert.Equal("j-1", item.GetProperty("jobExternalId").GetString());
        Assert.Equal("Active", item.GetProperty("status").GetString());
        Assert.Equal(Today.AddDays(-14).ToString("yyyy-MM-dd"), item.GetProperty("startDate").GetString());
        Assert.Equal(Today.AddDays(77).ToString("yyyy-MM-dd"), item.GetProperty("endDate").GetString());
        Assert.Equal(1, item.GetProperty("extensionCount").GetInt32());
        Assert.Equal(1, feed.GetProperty("totalItems").GetInt32());
    }

    [Fact]
    public async Task NeverCarriesRatesFacilityShiftOrReasons()
    {
        var token = NewClient("asg-norates");
        var ticket = await SubmitApplication(token, "a-1");
        SeedAssignment(ticket, Today.AddDays(-14), Today.AddDays(77), AssignmentStatusConstants.EndedEarly);

        var response = await Send(HttpMethod.Get, "api/v1/assignments", token);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        foreach (var forbidden in new[] { "payRate", "billRate", "ratePeriod", "margin", "facility", "shift", "endReason", "Secret" })
            Assert.DoesNotContain(forbidden, body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("EndedEarly", body);
    }

    [Fact]
    public async Task AnotherClientsPlacement_AndARecruitersTicketPlacement_AreNeverListed()
    {
        var a = NewClient("asg-a");
        var b = NewClient("asg-b");
        var ticketA = await SubmitApplication(a, "a-1");
        var ticketB = await SubmitApplication(b, "b-1");
        SeedAssignment(ticketA, Today.AddDays(-14), Today.AddDays(77));
        SeedAssignment(ticketB, Today.AddDays(-14), Today.AddDays(77));
        Guid staffTicket;
        using (var tenant = Open())
        {
            var candidateId = tenant.ExternalReference.First(x => x.EntityType == ExternalEntityTypeConstants.Candidate && x.IntegrationClient!.Slug == "asg-a").LocalId;
            var job = new TenantEntity.Job { Title = "Native", PipelineId = tenant.Pipeline.Single(x => x.IsDefault).Id };
            tenant.Job.Add(job);
            var ticket = new TenantEntity.Ticket
            {
                Title = "Staff", CandidateId = candidateId, JobId = job.Id, Source = "Career Site",
                CurrentStageId = tenant.PipelineStage.OrderBy(x => x.Ordinal).First().Id, CurrentStageEnteredAt = DateTime.UtcNow, PortalToken = Guid.NewGuid().ToString("N"),
            };
            tenant.Ticket.Add(ticket);
            tenant.SaveChanges();
            staffTicket = ticket.Id;
        }
        SeedAssignment(staffTicket, Today.AddDays(-14), Today.AddDays(77));

        var forA = await Json(await Send(HttpMethod.Get, "api/v1/assignments", a));
        var forB = await Json(await Send(HttpMethod.Get, "api/v1/assignments", b));

        Assert.Equal("a-1", Assert.Single(forA.GetProperty("items").EnumerateArray()).GetProperty("applicationExternalId").GetString());
        Assert.Equal("b-1", Assert.Single(forB.GetProperty("items").EnumerateArray()).GetProperty("applicationExternalId").GetString());
    }

    [Fact]
    public async Task FiltersByStatus_ScheduledActiveCompletedAndTheStoredOnes()
    {
        var token = NewClient("asg-status");
        var scheduled = await SubmitApplication(token, "a-sched", "j-1", "c-1");
        var active = await SubmitApplication(token, "a-active", "j-2", "c-2");
        var completed = await SubmitApplication(token, "a-done", "j-3", "c-3");
        var ended = await SubmitApplication(token, "a-ended", "j-4", "c-4");
        var cancelled = await SubmitApplication(token, "a-cancelled", "j-5", "c-5");
        SeedAssignment(scheduled, Today.AddDays(7), Today.AddDays(98));
        SeedAssignment(active, Today.AddDays(-14), Today.AddDays(77));
        SeedAssignment(completed, Today.AddDays(-100), Today.AddDays(-9));
        SeedAssignment(ended, Today.AddDays(-30), Today.AddDays(-5), AssignmentStatusConstants.EndedEarly);
        SeedAssignment(cancelled, Today.AddDays(7), Today.AddDays(98), AssignmentStatusConstants.Cancelled);

        async Task<string[]> Ids(string query) =>
            (await Json(await Send(HttpMethod.Get, $"api/v1/assignments{query}", token))).GetProperty("items").EnumerateArray()
            .Select(x => x.GetProperty("applicationExternalId").GetString()!).OrderBy(x => x, StringComparer.Ordinal).ToArray();

        Assert.Equal(5, (await Ids(string.Empty)).Length);
        Assert.Equal(["a-sched"], await Ids("?status=Scheduled"));
        Assert.Equal(["a-active"], await Ids("?status=Active"));
        Assert.Equal(["a-done"], await Ids("?status=Completed"));
        Assert.Equal(["a-ended"], await Ids("?status=EndedEarly"));
        Assert.Equal(["a-cancelled"], await Ids("?status=Cancelled"));
    }

    [Fact]
    public async Task IsAFeedOrderedByLastChange_WithPagingAndACursor()
    {
        var token = NewClient("asg-feed");
        var first = await SubmitApplication(token, "a-1", "j-1", "c-1");
        var second = await SubmitApplication(token, "a-2", "j-2", "c-2");
        SeedAssignment(first, Today.AddDays(-14), Today.AddDays(77));
        await Task.Delay(20);
        SeedAssignment(second, Today.AddDays(-14), Today.AddDays(77));

        var page1 = await Json(await Send(HttpMethod.Get, "api/v1/assignments?pageSize=1", token));
        var page2 = await Json(await Send(HttpMethod.Get, "api/v1/assignments?pageSize=1&page=2", token));

        Assert.Equal("a-1", page1.GetProperty("items")[0].GetProperty("applicationExternalId").GetString());
        Assert.True(page1.GetProperty("hasMore").GetBoolean());
        Assert.Equal("a-2", page2.GetProperty("items")[0].GetProperty("applicationExternalId").GetString());
        Assert.False(page2.GetProperty("hasMore").GetBoolean());
        var cursor = page2.GetProperty("nextUpdatedSince").GetDateTime();
        var since = await Json(await Send(HttpMethod.Get, $"api/v1/assignments?updatedSince={Uri.EscapeDataString(cursor.ToString("O"))}", token));
        Assert.Equal("a-2", Assert.Single(since.GetProperty("items").EnumerateArray()).GetProperty("applicationExternalId").GetString());
    }

    [Fact]
    public async Task APageSizeOverTheLimit_Is422()
    {
        var token = NewClient("asg-limit");

        var response = await Send(HttpMethod.Get, "api/v1/assignments?pageSize=500", token);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task ThereIsNoWriteRoute_AndTheDocumentListsOnlyTheRead()
    {
        var token = NewClient("asg-readonly");

        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
            Assert.NotEqual(HttpStatusCode.OK, (await Send(method, "api/v1/assignments", token, new { })).StatusCode);

        var document = await Json(await _client.GetAsync("swagger/v1/swagger.json"));
        var path = document.GetProperty("paths").GetProperty("/api/v1/assignments");
        Assert.True(path.TryGetProperty("get", out _));
        Assert.False(path.TryGetProperty("post", out _) || path.TryGetProperty("put", out _) || path.TryGetProperty("delete", out _));
    }

    [Fact]
    public async Task NoToken_UnboundToken_AndInactiveClient_AreRefused()
    {
        var unbound = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(unbound, _factory.TenantId, null, "legacy", integrationClientId: null);
        var clientId = _factory.SeedClient("asg-inactive", "asg-inactive", isActive: false);
        var inactive = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(inactive, _factory.TenantId, null, "t", clientId);

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("api/v1/assignments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, "api/v1/assignments", unbound)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(HttpMethod.Get, "api/v1/assignments", inactive)).StatusCode);
    }
}
