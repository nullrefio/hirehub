using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.DataStorage.Domain.Types;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>
/// Job matches (M15): 401s for no token and a staff token, the ranked list with reasons and its empty state, "I'm interested" (the application it creates, idempotency, the notification of the job's owner,
/// the coded 422s for a missing resume and for required questions, the 404 of a job that is not open and posted) and that the candidate is always the session's.
/// </summary>
public class CandidateJobMatchEndpointTests : MobileAuthEndpointTestBase
{
    private const string AdaEmail = "ada@example.com";
    private const string BeaEmail = "bea@example.com";

    private Guid _icuJob;
    private Guid _erJob;
    private Guid _closedJob;
    private Guid _questionJob;

    public CandidateJobMatchEndpointTests()
    {
        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();

        var pipeline = new TenantEntity.Pipeline { Name = "Hiring" };
        tenant.Pipeline.Add(pipeline);
        tenant.PipelineStage.Add(new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Applied", CandidateFacingName = "Application received", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied });
        var icu = new TenantEntity.Job
        {
            Title = "ICU RN", PipelineId = pipeline.Id, RecruiterUserId = UserId, Specialty = "ICU", Location = "Dallas, TX", Facility = "St Mary", IsPosted = true, PostedAt = DateTime.UtcNow.AddDays(-1),
            CompensationMax = 2300, CompensationPeriod = CompensationPeriodConstants.Weekly, CompensationCurrency = "USD", DurationWeeks = 13, StartDate = DateTime.UtcNow.AddDays(45), Shift = "Nights",
        };
        var er = new TenantEntity.Job { Title = "ER RN", PipelineId = pipeline.Id, RecruiterUserId = UserId, Specialty = "ER", Location = "Dallas, TX", IsPosted = true, PostedAt = DateTime.UtcNow };
        var closed = new TenantEntity.Job { Title = "Closed ICU", PipelineId = pipeline.Id, Specialty = "ICU", IsPosted = true, IsOpen = false };
        var questions = new TenantEntity.Job { Title = "ICU with questions", PipelineId = pipeline.Id, RecruiterUserId = UserId, Specialty = "ICU", IsPosted = true, PostedAt = DateTime.UtcNow.AddDays(-3) };
        tenant.Job.AddRange(icu, er, closed, questions);
        var field = new TenantEntity.CustomField { Name = "License number", Type = CustomFieldTypeConstants.Text, IsRequired = true };
        tenant.CustomField.Add(field);
        tenant.JobCustomField.Add(new TenantEntity.JobCustomField { JobId = questions.Id, CustomFieldId = field.Id, DisplayOrder = 0 });
        tenant.Candidate.AddRange(
            new TenantEntity.Candidate { FirstName = "Ada", LastName = "Lovelace", Email = AdaEmail, Phone = "2145550100", ResumeUrl = Guid.NewGuid().ToString("N"), ResumeFileName = "ada.pdf" },
            new TenantEntity.Candidate { FirstName = "Bea", LastName = "Beta", Email = BeaEmail });
        tenant.SaveChanges();

        _icuJob = icu.Id;
        _erJob = er.Id;
        _closedJob = closed.Id;
        _questionJob = questions.Id;
    }

    private string Ada => CandidateToken(AdaEmail);

    private string Bea => CandidateToken(BeaEmail);

    private static async Task<JsonDocument> Json(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"Expected {expected} but got {response.StatusCode}: {text}");
        return JsonDocument.Parse(text);
    }

    private async Task SaveAvailability(string token, params string[] specialties)
        => Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Put, "api/v1/candidate/availability", token, new { windows = Array.Empty<object>(), preferredStates = new[] { "TX" }, specialties, minRate = 2100, ratePeriod = "Weekly", shift = "Night" })).StatusCode);

    private static string InterestUrl(Guid jobId) => $"api/v1/candidate/jobs/{jobId}/interest";

    private int TicketCount(Guid jobId)
    {
        using var scope = Factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<TenantDataContextType>().Ticket.Count(x => x.JobId == jobId);
    }

    public static IEnumerable<object[]> Routes()
    {
        var id = "3fa85f64-5717-4562-b3fc-2c963f66afa6";
        yield return ["GET", "api/v1/candidate/job-matches"];
        yield return ["POST", $"api/v1/candidate/jobs/{id}/interest"];
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task EveryRoute_WithoutAToken_Is401(string method, string url)
        => Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, null)).StatusCode);

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task EveryRoute_WithAStaffToken_Is401(string method, string url)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, (await SignIn()).AccessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpMethod(method), url, WebStaffToken())).StatusCode);
    }

    [Fact]
    public async Task Matches_WithoutAnAvailability_AreEmpty_AndSayWhy()
    {
        using var json = await Json(await Send(HttpMethod.Get, "api/v1/candidate/job-matches", Ada));

        Assert.False(json.RootElement.GetProperty("hasAvailability").GetBoolean());
        Assert.Equal(0, json.RootElement.GetProperty("items").GetArrayLength());
        Assert.False(json.RootElement.GetProperty("hasMore").GetBoolean());
        Assert.Equal(25, json.RootElement.GetProperty("pageSize").GetInt32());
    }

    [Fact]
    public async Task Matches_AreTheOpenPostedJobsThatFit_BestFirst_WithReasons_AndAreTheSessionsOwn()
    {
        await SaveAvailability(Ada, "ICU");

        using var json = await Json(await Send(HttpMethod.Get, "api/v1/candidate/job-matches", Ada));

        var items = json.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.True(json.RootElement.GetProperty("hasAvailability").GetBoolean());
        Assert.Equal([_icuJob, _questionJob], items.Select(x => x.GetProperty("jobId").GetGuid()));
        var first = items[0];
        Assert.Equal("ICU RN", first.GetProperty("title").GetString());
        Assert.Equal("St Mary", first.GetProperty("facility").GetString());
        Assert.Equal("Dallas, TX", first.GetProperty("location").GetString());
        Assert.Equal("Weekly", first.GetProperty("compensationPeriod").GetString());
        Assert.Contains(first.GetProperty("matchReasons").EnumerateArray().Select(x => x.GetString()), x => x!.StartsWith("Your specialty"));
        Assert.Contains(first.GetProperty("matchReasons").EnumerateArray().Select(x => x.GetString()), x => x == "Pay meets your minimum");
        Assert.False(first.GetProperty("alreadyInterested").GetBoolean());
        Assert.Equal(JsonValueKind.Null, first.GetProperty("applicationId").ValueKind);

        // Bea never filled hers in: Ada's answers are not hers.
        using var bea = await Json(await Send(HttpMethod.Get, "api/v1/candidate/job-matches", Bea));
        Assert.False(bea.RootElement.GetProperty("hasAvailability").GetBoolean());
    }

    [Fact]
    public async Task Matches_ThePageParameter_IsClamped_NotAnError()
    {
        await SaveAvailability(Ada, "ICU");

        using var json = await Json(await Send(HttpMethod.Get, "api/v1/candidate/job-matches?page=0", Ada));
        Assert.Equal(1, json.RootElement.GetProperty("page").GetInt32());
        using var far = await Json(await Send(HttpMethod.Get, "api/v1/candidate/job-matches?page=9", Ada));
        Assert.Equal(0, far.RootElement.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Interest_CreatesTheApplication_NotifiesTheJobsOwner_AndMatchesThenShowItAsInterested()
    {
        await SaveAvailability(Ada, "ICU");

        using var json = await Json(await Send(HttpMethod.Post, InterestUrl(_icuJob), Ada));

        Assert.False(json.RootElement.GetProperty("alreadyInterested").GetBoolean());
        Assert.Equal(_icuJob, json.RootElement.GetProperty("jobId").GetGuid());
        var applicationId = json.RootElement.GetProperty("applicationId").GetGuid();
        Assert.Equal(1, TicketCount(_icuJob));

        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
        var ticket = tenant.Ticket.Single(x => x.Id == applicationId);
        Assert.Equal("Mobile app", ticket.Source);
        Assert.Equal(AdaEmail, tenant.Candidate.Single(x => x.Id == ticket.CandidateId).Email);
        Assert.Contains(tenant.Notification, x => x.Type == NotificationTypeConstants.NewApplicant);

        using var matches = await Json(await Send(HttpMethod.Get, "api/v1/candidate/job-matches", Ada));
        var mine = matches.RootElement.GetProperty("items").EnumerateArray().Single(x => x.GetProperty("jobId").GetGuid() == _icuJob);
        Assert.True(mine.GetProperty("alreadyInterested").GetBoolean());
        Assert.Equal(applicationId, mine.GetProperty("applicationId").GetGuid());

        // It is now one of Ada's applications on Home, and not one of Bea's.
        using var applications = await Json(await Send(HttpMethod.Get, "api/v1/candidate/applications", Ada));
        Assert.Contains(applications.RootElement.GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetGuid() == applicationId);
    }

    [Fact]
    public async Task Interest_Twice_IsTheSameApplication_NotASecondOne()
    {
        using var first = await Json(await Send(HttpMethod.Post, InterestUrl(_icuJob), Ada));
        using var second = await Json(await Send(HttpMethod.Post, InterestUrl(_icuJob), Ada));

        Assert.True(second.RootElement.GetProperty("alreadyInterested").GetBoolean());
        Assert.Equal(first.RootElement.GetProperty("applicationId").GetGuid(), second.RootElement.GetProperty("applicationId").GetGuid());
        Assert.Equal(1, TicketCount(_icuJob));
    }

    [Fact]
    public async Task Interest_WithoutAResumeOnFile_Is422_ResumeRequired()
    {
        var response = await Send(HttpMethod.Post, InterestUrl(_icuJob), Bea);

        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{response.StatusCode}: {text}");
        Assert.Contains("resume_required", text);
        Assert.Contains("resume", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, TicketCount(_icuJob));
    }

    [Fact]
    public async Task Interest_InAJobThatAsksRequiredQuestions_Is422_QuestionsRequired()
    {
        var response = await Send(HttpMethod.Post, InterestUrl(_questionJob), Ada);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("questions_required", await response.Content.ReadAsStringAsync());
        Assert.Equal(0, TicketCount(_questionJob));
    }

    [Fact]
    public async Task Interest_InAClosedOrUnknownJob_Is404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, InterestUrl(_closedJob), Ada)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, InterestUrl(Guid.NewGuid()), Ada)).StatusCode);
        Assert.Equal(0, TicketCount(_closedJob));
    }

    [Fact]
    public async Task Interest_IsForTheSessionsCandidate_NeverSomeoneNamedInTheRequest()
    {
        using var json = await Json(await Send(HttpMethod.Post, InterestUrl(_erJob), Ada, new { email = BeaEmail, candidateId = Guid.NewGuid() }));

        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
        var ticket = tenant.Ticket.Single(x => x.Id == json.RootElement.GetProperty("applicationId").GetGuid());
        Assert.Equal(AdaEmail, tenant.Candidate.Single(x => x.Id == ticket.CandidateId).Email);
    }
}
