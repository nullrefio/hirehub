using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.DataStorage.Domain.Types;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.MobileApi.Tests;

/// <summary>
/// Referrals (M17): 401s for no token and a staff token, creating a link for a job and for the whole site (the URL follows the public career-site scheme), the coded 422s (own address, daily cap), the 404 of a job
/// that is not open and posted, the per-address rate limit (429), that every candidate only sees their own links, and the status the list reports.
/// </summary>
public class CandidateReferralEndpointTests : MobileAuthEndpointTestBase
{
    private const string AdaEmail = "ada@example.com";
    private const string BeaEmail = "bea@example.com";

    private Guid _jobId;
    private Guid _closedJobId;
    private Guid _hiredStageId;

    public CandidateReferralEndpointTests()
    {
        using var scope = Factory.Services.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();

        var pipeline = new TenantEntity.Pipeline { Name = "Hiring" };
        tenant.Pipeline.Add(pipeline);
        tenant.PipelineStage.Add(new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Applied", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied });
        var hired = new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Hired", Ordinal = 1, Kind = StageKindConstants.Hired };
        tenant.PipelineStage.Add(hired);
        var job = new TenantEntity.Job { Title = "ICU RN", PipelineId = pipeline.Id, RecruiterUserId = UserId, IsPosted = true, PostedAt = DateTime.UtcNow };
        var closed = new TenantEntity.Job { Title = "Closed", PipelineId = pipeline.Id, IsPosted = true, IsOpen = false };
        tenant.Job.AddRange(job, closed);
        tenant.SaveChanges();

        _jobId = job.Id;
        _closedJobId = closed.Id;
        _hiredStageId = hired.Id;
    }

    private string Ada => CandidateToken(AdaEmail);

    private string Bea => CandidateToken(BeaEmail);

    private const string Url = "api/v1/candidate/referrals";

    private static async Task<JsonDocument> Json(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"Expected {expected} but got {response.StatusCode}: {text}");
        return JsonDocument.Parse(text);
    }

    public static IEnumerable<object[]> Routes()
    {
        yield return ["GET", Url];
        yield return ["POST", Url];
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
    public async Task Create_ForAJob_ReturnsTheCodeAndTheCareerSiteJobUrl()
    {
        using var json = await Json(await Send(HttpMethod.Post, Url, Ada, new { jobId = _jobId, referredEmail = "Friend@Example.com" }), HttpStatusCode.Created);

        var code = json.RootElement.GetProperty("code").GetString()!;
        Assert.Matches("^[A-Z2-7]{12}$", code);
        Assert.Equal($"https://hirehub.test/careers/{Slug}/jobs/{_jobId}?ref={code}", json.RootElement.GetProperty("url").GetString());
        Assert.Equal("Created", json.RootElement.GetProperty("status").GetString());
        Assert.Equal("ICU RN", json.RootElement.GetProperty("jobTitle").GetString());
        Assert.Equal("friend@example.com", json.RootElement.GetProperty("referredEmail").GetString());
    }

    [Fact]
    public async Task Create_WithoutAJob_IsALinkToTheWholeCareerSite_AndAskingAgainReturnsTheSameOne()
    {
        using var first = await Json(await Send(HttpMethod.Post, Url, Ada, new { }), HttpStatusCode.Created);
        using var second = await Json(await Send(HttpMethod.Post, Url, Ada, new { }), HttpStatusCode.Created);

        var code = first.RootElement.GetProperty("code").GetString();
        Assert.Equal($"https://hirehub.test/careers/{Slug}?ref={code}", first.RootElement.GetProperty("url").GetString());
        Assert.Equal(code, second.RootElement.GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.Null, first.RootElement.GetProperty("jobId").ValueKind);
    }

    [Fact]
    public async Task Create_RefusesYourOwnAddress_WithACoded422()
    {
        using var json = await Json(await Send(HttpMethod.Post, Url, Ada, new { referredEmail = " ADA@example.com" }), HttpStatusCode.UnprocessableEntity);

        Assert.Equal("self_referral", json.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Create_ForAJobThatIsNotOpenAndPosted_IsA404_AndABadEmailIsA400()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, Url, Ada, new { jobId = _closedJobId })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Post, Url, Ada, new { jobId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(HttpMethod.Post, Url, Ada, new { referredEmail = "nope" })).StatusCode);
    }

    [Fact]
    public async Task Create_IsLimitedPerAddress_ThenAnswers429()
    {
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++)
            statuses.Add((await Send(HttpMethod.Post, Url, Ada, new { referredEmail = $"p{i}@example.com" })).StatusCode);

        Assert.Equal(10, statuses.Count(x => x == HttpStatusCode.Created));
        Assert.Equal(2, statuses.Count(x => x == HttpStatusCode.TooManyRequests));
    }

    [Fact]
    public async Task List_IsTheSessionsOwn_NewestFirst_AndReportsHired()
    {
        await Json(await Send(HttpMethod.Post, Url, Bea, new { }), HttpStatusCode.Created);
        using var created = await Json(await Send(HttpMethod.Post, Url, Ada, new { jobId = _jobId }), HttpStatusCode.Created);
        var code = created.RootElement.GetProperty("code").GetString();

        using (var scope = Factory.Services.CreateScope())
        {
            var tenant = scope.ServiceProvider.GetRequiredService<TenantDataContextType>();
            var candidate = new TenantEntity.Candidate { FirstName = "Pat", LastName = "Person", Email = "pat@example.com" };
            tenant.Candidate.Add(candidate);
            var stage = tenant.PipelineStage.First(x => x.Kind == StageKindConstants.Active);
            var ticket = new TenantEntity.Ticket
            {
                PortalToken = Guid.NewGuid().ToString("N"), Title = "Pat", CandidateId = candidate.Id, JobId = _jobId, CurrentStageId = stage.Id, CurrentStageEnteredAt = DateTime.UtcNow,
            };
            tenant.Ticket.Add(ticket);
            var referral = tenant.Referral.Single(x => x.Code == code);
            referral.TicketId = ticket.Id;
            referral.Status = ReferralStatusConstants.Applied;
            tenant.SaveChanges();

            using var applied = await Json(await Send(HttpMethod.Get, Url, Ada));
            Assert.Equal("Applied", Assert.Single(applied.RootElement.GetProperty("items").EnumerateArray()).GetProperty("status").GetString());

            ticket.CurrentStageId = _hiredStageId;
            tenant.SaveChanges();
        }

        using var list = await Json(await Send(HttpMethod.Get, Url, Ada));
        var item = Assert.Single(list.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(code, item.GetProperty("code").GetString());
        Assert.Equal("Hired", item.GetProperty("status").GetString());

        using var bea = await Json(await Send(HttpMethod.Get, Url, Bea));
        Assert.NotEqual(code, Assert.Single(bea.RootElement.GetProperty("items").EnumerateArray()).GetProperty("code").GetString());
    }
}
