using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Nullref.HireHub.DataStorage.Domain.Types;
using Nullref.HireHub.Services.Core.Features.Audit.Utilities;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>
/// Chunk 46e against the real IntegrationApi pipeline: /applications (writes are batch-only: POST /applications:batch to submit and
/// POST /applications:withdraw to withdraw, each answering 200 with a per-item status and, for a failed item, the 409, 404, 403 and 422
/// codes), GET, the change feed, the candidate's `applications` array, client isolation (client B using client A's ids always gets
/// application_not_found / job_not_found), the audit actor, and "no automation fires" end to end.
/// </summary>
public class ApplicationEndpointTests : IClassFixture<IntegrationApiFactory>
{
    private readonly IntegrationApiFactory _factory;
    private readonly HttpClient _client;

    public ApplicationEndpointTests(IntegrationApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private (string Token, Guid TokenId, Guid ClientId) NewClient(string slug, bool canReadPostings = false)
    {
        var clientId = _factory.SeedClient(slug, slug, canReadPostings: canReadPostings);
        var token = "hh_" + Guid.NewGuid().ToString("N");
        var tokenId = _factory.InsertToken(token, _factory.TenantId, null, "t", clientId);
        return (token, tokenId, clientId);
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

    private static string UniqueEmail() => $"{Guid.NewGuid():N}@example.com";

    private TenantDataContextType Open() => TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);

    /// <summary>Posts ONE item (the body plus its <c>externalId</c>) to a batch route; the response is the whole 200 envelope.</summary>
    private Task<HttpResponseMessage> PostOne(string token, string route, string externalId, object body)
    {
        var item = JsonSerializer.SerializeToNode(body)!.AsObject();
        item["externalId"] = externalId;
        return Send(HttpMethod.Post, route, token, new JsonObject { ["items"] = new JsonArray(item) }.ToJsonString());
    }

    /// <summary>The single item of a one-item batch's 200 answer: <c>status</c>, <c>externalId</c>, <c>application</c> or <c>error</c>.</summary>
    private static async Task<JsonElement> OnlyItem(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        Assert.Equal(1, json.GetProperty("items").GetArrayLength());
        return json.GetProperty("items")[0];
    }

    /// <summary>Submits ONE application through <c>POST /applications:batch</c>; returns the item result.</summary>
    private async Task<JsonElement> Submit(string token, string externalId, object body)
        => await OnlyItem(await PostOne(token, "api/v1/applications:batch", externalId, body));

    /// <summary>Withdraws ONE application through <c>POST /applications:withdraw</c>; returns the item result.</summary>
    private async Task<JsonElement> WithdrawOne(string token, string externalId, string? reason = null)
        => await OnlyItem(await PostOne(token, "api/v1/applications:withdraw", externalId, new { reason }));

    /// <summary>Writes ONE job through <c>POST /jobs:batch</c>; returns the item result.</summary>
    private async Task<JsonElement> PutJob(string token, string externalId, object body)
        => await OnlyItem(await PostOne(token, "api/v1/jobs:batch", externalId, body));

    /// <summary>Writes ONE candidate through <c>POST /candidates:batch</c> (the only candidate write route); the item must not have failed. Returns the whole 200 response.</summary>
    private async Task<HttpResponseMessage> PutCandidate(string token, string externalId, string firstName, string lastName, string email, string? phone = null)
    {
        var response = await PostOne(token, "api/v1/candidates:batch", externalId, new { firstName, lastName, email, phone });
        var json = await Json(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual("Failed", json.GetProperty("items")[0].GetProperty("status").GetString());
        return response;
    }

    private static void AssertFailed(JsonElement item, string code, int status)
    {
        Assert.Equal("Failed", item.GetProperty("status").GetString());
        Assert.Equal(code, item.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(status, item.GetProperty("error").GetProperty("status").GetInt32());
        Assert.False(item.TryGetProperty("application", out var application) && application.ValueKind != JsonValueKind.Null);
    }

    /// <summary>The client pushes a job and a candidate; returns the candidate's external id.</summary>
    private async Task<(string Job, string Candidate)> Arrange(string token, string job = "4821", string candidate = "c-1", string? email = null)
    {
        var pushed = await PutJob(token, job, new { title = "Travel PT", status = "Open", postToCareerSite = false });
        Assert.NotEqual("Failed", pushed.GetProperty("status").GetString());
        await PutCandidate(token, candidate, "Dana", "Reyes", email ?? UniqueEmail(), "+15125550100");
        return (job, candidate);
    }

    private static object Application(string job = "4821", string candidate = "c-1", string? coverLetter = null, string? source = null, object? supplemental = null, DateTime? appliedAt = null)
        => new { candidateExternalId = candidate, jobExternalId = job, coverLetter, source, supplementalAnswers = supplemental, appliedAt };

    private Guid AddWithdrawnStage()
    {
        using var tenant = Open();
        var pipelineId = tenant.Pipeline.Single(x => x.IsDefault).Id;
        var existing = tenant.PipelineStage.FirstOrDefault(x => x.PipelineId == pipelineId && x.Kind == StageKindConstants.Withdrawn);
        if (existing != null)
            return existing.Id;

        var stage = new TenantEntity.PipelineStage
        {
            PipelineId = pipelineId, Name = "Withdrawn", Ordinal = 50, Kind = StageKindConstants.Withdrawn, Milestone = StageMilestoneConstants.Archived,
        };
        tenant.PipelineStage.Add(stage);
        // The seeded pipeline has a persisted workflow (only its rows apply), so a stage added behind PipelineService's back needs
        // its own "any Active stage -> Withdrawn" transition for a withdraw to be allowed.
        tenant.StageTransition.Add(new TenantEntity.StageTransition { PipelineId = pipelineId, FromStageId = null, ToStageId = stage.Id, Name = "Withdraw", IsActive = true });
        tenant.SaveChanges();
        return stage.Id;
    }

    // ---------- create / replay ----------

    [Fact]
    public async Task Batch_NewApplication_IsCreatedWithTheSpecShape_AndTheSameRequestAgainIsIgnored()
    {
        var (token, _, _) = NewClient("app-shape");
        await Arrange(token);
        var body = Application(coverLetter: "I love ortho.", source: "Indeed", appliedAt: new DateTime(2026, 9, 29, 13, 58, 0, DateTimeKind.Utc),
            supplemental: new[] { new { question = "Compact licence?", answer = "Yes" } });

        var created = await Submit(token, "a-5531", body);
        var replay = await Submit(token, "a-5531", body);

        Assert.Equal("Created", created.GetProperty("status").GetString());
        Assert.Equal("a-5531", created.GetProperty("externalId").GetString());
        var json = created.GetProperty("application");
        Assert.Equal("a-5531", json.GetProperty("externalId").GetString());
        Assert.Equal("c-1", json.GetProperty("candidateExternalId").GetString());
        Assert.Equal("4821", json.GetProperty("jobExternalId").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("postingId").ValueKind);
        Assert.Equal("InReview", json.GetProperty("status").GetString());
        Assert.Equal("Active", json.GetProperty("stageKind").GetString());
        Assert.Equal("Applied", json.GetProperty("milestone").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("stageLabel").GetString()));
        Assert.Equal(new DateTime(2026, 9, 29, 13, 58, 0, DateTimeKind.Utc), json.GetProperty("appliedAt").GetDateTime().ToUniversalTime());
        Assert.StartsWith("https://hirehub.example/careers/acme/portal/", json.GetProperty("portalUrl").GetString());
        Assert.Equal(0, json.GetProperty("pendingActions").GetArrayLength());
        Assert.True(json.GetProperty("created").GetBoolean());
        Assert.True(json.TryGetProperty("updatedAt", out _));
        Assert.True(json.TryGetProperty("enteredStageAt", out _));
        Assert.Equal(JsonValueKind.Null, json.GetProperty("outcomeReason").ValueKind);

        Assert.Equal("Ignored", replay.GetProperty("status").GetString());
        var replayJson = replay.GetProperty("application");
        Assert.False(replayJson.GetProperty("created").GetBoolean());
        Assert.Equal(json.GetProperty("id").GetGuid(), replayJson.GetProperty("id").GetGuid());
        using var tenant = Open();
        Assert.Equal(1, tenant.Ticket.Count(x => x.Id == json.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task SingleApplicationWriteRoutes_DoNotExist()
    {
        var (token, _, _) = NewClient("app-nosingle");
        await Arrange(token);

        var put = await Send(HttpMethod.Put, "api/v1/applications/a-1", token, Application());
        var withdraw = await Send(HttpMethod.Post, "api/v1/applications/a-1/withdraw", token, new { reason = "x" });

        Assert.True(put.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotFound, $"PUT /applications/{{externalId}} answered {(int)put.StatusCode}");
        Assert.True(withdraw.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotFound, $"POST /applications/{{externalId}}/withdraw answered {(int)withdraw.StatusCode}");
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "api/v1/applications/a-1", token)).StatusCode);
    }

    [Fact]
    public async Task Batch_StoresTheClientSourceSubmissionAndAnInitialAutomatedTransition()
    {
        var (token, _, clientId) = NewClient("app-store");
        await Arrange(token);

        var created = (await Submit(token, "a-1",
            Application(coverLetter: "Hello", source: "Indeed", supplemental: new[] { new { question = "Q", answer = "A" } }))).GetProperty("application");

        using var tenant = Open();
        var ticket = tenant.Ticket.AsNoTracking().Single(x => x.Id == created.GetProperty("id").GetGuid());
        Assert.Equal(clientId, ticket.IntegrationClientId);
        Assert.Equal("app-store / Indeed", ticket.Source);
        Assert.Equal("Hello", ticket.ExternalSubmission!.CoverLetter);
        Assert.Equal("A", Assert.Single(ticket.ExternalSubmission.SupplementalAnswers).Answer);
        var transition = Assert.Single(tenant.TicketStageTransition.Where(x => x.TicketId == ticket.Id));
        Assert.True(transition.IsAutomated);
        Assert.Null(transition.ActorUserId);
    }

    [Fact]
    public async Task Batch_FailedItems_CarryStableCodesAndStatuses()
    {
        var (token, _, _) = NewClient("app-codes");
        await Arrange(token);
        await PutCandidate(token, "c-2", "Sam", "Ng", UniqueEmail());
        Assert.Equal("Created", (await Submit(token, "a-1", Application())).GetProperty("status").GetString());

        var unknownJob = await Submit(token, "a-2", Application(job: "nope"));
        var unknownCandidate = await Submit(token, "a-2", Application(candidate: "nobody"));
        var conflict = await Submit(token, "a-1", Application(candidate: "c-2"));
        var duplicate = await Submit(token, "a-3", Application());
        var invalid = await Submit(token, "a-4", new { jobExternalId = "4821" });
        var badId = await Submit(token, "bad id!", Application());

        AssertFailed(unknownJob, "job_not_found", 404);
        AssertFailed(unknownCandidate, "candidate_not_found", 404);
        AssertFailed(conflict, "application_external_id_conflict", 409);
        AssertFailed(duplicate, "duplicate_application", 409);
        AssertFailed(invalid, "validation_failed", 422);
        AssertFailed(badId, "validation_failed", 422);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "api/v1/applications/a-3", token)).StatusCode);
    }

    [Fact]
    public async Task Batch_InlineCandidate_IsUpsertedFirst()
    {
        var (token, _, _) = NewClient("app-inline");
        await PutJob(token, "4821", new { title = "Travel PT", status = "Open" });

        var item = await Submit(token, "a-1", new
        {
            candidate = new { externalId = "c-77", firstName = "Eli", lastName = "Park", email = UniqueEmail() },
            jobExternalId = "4821",
        });

        Assert.Equal("Created", item.GetProperty("status").GetString());
        Assert.Equal("c-77", item.GetProperty("application").GetProperty("candidateExternalId").GetString());
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, "api/v1/candidates/c-77", token)).StatusCode);
    }

    [Fact]
    public async Task Batch_BlocklistedEmail_FailsTheItemWith403Blocked()
    {
        var (token, _, _) = NewClient("app-blocked");
        var email = UniqueEmail();
        await Arrange(token, email: email);
        using (var tenant = Open())
        {
            tenant.SpamBlocklistEntry.Add(new TenantEntity.SpamBlocklistEntry { Type = SpamBlocklistEntryTypeConstants.Email, Value = email, AddedByUserId = Guid.NewGuid() });
            tenant.SaveChanges();
        }

        var item = await Submit(token, "a-1", Application());

        AssertFailed(item, "blocked", 403);
    }

    [Fact]
    public async Task Batch_ForAnotherClientsExternalJob_Is409ApplyOnSourceSite_AndForAHireHubPostingNeedsTheOptIn()
    {
        var (theirs, _, _) = NewClient("app-src-b");
        var (mine, _, _) = NewClient("app-src-a", canReadPostings: true);
        var (unlisted, _, _) = NewClient("app-src-c");
        var external = (await PutJob(theirs, "b-job",
            new { title = "External", status = "Open", postToCareerSite = true, externalUrl = "https://board-b.example/jobs/1" })).GetProperty("job");
        var native = SeedPostedNativeJob();
        await PutCandidate(mine, "c-1", "Dana", "Reyes", UniqueEmail());
        await PutCandidate(unlisted, "c-1", "Dana", "Reyes", UniqueEmail());

        var toExternal = await Submit(mine, "a-1", new { candidateExternalId = "c-1", postingId = external.GetProperty("id").GetGuid() });
        var withoutOptIn = await Submit(unlisted, "a-1", new { candidateExternalId = "c-1", postingId = native });
        var toNative = await Submit(mine, "a-1", new { candidateExternalId = "c-1", postingId = native });

        AssertFailed(toExternal, "apply_on_source_site", 409);
        AssertFailed(withoutOptIn, "postings_not_enabled", 403);
        Assert.Equal("Created", toNative.GetProperty("status").GetString());
        var json = toNative.GetProperty("application");
        Assert.Equal(native, json.GetProperty("postingId").GetGuid());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("jobExternalId").ValueKind);
    }

    private Guid SeedPostedNativeJob()
    {
        using var tenant = Open();
        var job = new TenantEntity.Job
        {
            Title = "Native", PipelineId = tenant.Pipeline.Single(x => x.IsDefault).Id, IsPosted = true, IsOpen = true, PostedAt = DateTime.UtcNow,
        };
        tenant.Job.Add(job);
        tenant.SaveChanges();
        return job.Id;
    }

    // ---------- get / feed / withdraw ----------

    [Fact]
    public async Task Get_ReturnsTheApplication_AndTheCandidateGetListsIt()
    {
        var (token, _, _) = NewClient("app-get");
        await Arrange(token);
        var created = (await Submit(token, "a-1", Application())).GetProperty("application");

        var got = await Send(HttpMethod.Get, "api/v1/applications/a-1", token);
        var candidate = await Json(await Send(HttpMethod.Get, "api/v1/candidates/c-1", token));

        Assert.Equal(HttpStatusCode.OK, got.StatusCode);
        var json = await Json(got);
        Assert.Equal(created.GetProperty("id").GetGuid(), json.GetProperty("id").GetGuid());
        Assert.False(json.GetProperty("created").GetBoolean());
        var applications = candidate.GetProperty("applications");
        Assert.Equal(1, applications.GetArrayLength());
        Assert.Equal("a-1", applications[0].GetProperty("externalId").GetString());
    }

    [Fact]
    public async Task Feed_HasTheEnvelope_ScopedToTheClient_AndFiltersByStatus()
    {
        var (a, _, _) = NewClient("app-feed-a");
        var (b, _, _) = NewClient("app-feed-b");
        await Arrange(a);
        await Arrange(b);
        await Submit(a, "a-1", Application());
        await Submit(b, "b-1", Application());

        var feed = await Json(await Send(HttpMethod.Get, "api/v1/applications?pageSize=10", a));
        var filtered = await Json(await Send(HttpMethod.Get, "api/v1/applications?status=Hired", a));
        var tooBig = await Send(HttpMethod.Get, "api/v1/applications?pageSize=201", a);
        var badStatus = await Send(HttpMethod.Get, "api/v1/applications?status=Bogus", a);

        Assert.Equal(1, feed.GetProperty("items").GetArrayLength());
        Assert.Equal("a-1", feed.GetProperty("items")[0].GetProperty("externalId").GetString());
        Assert.Equal(1, feed.GetProperty("totalItems").GetInt32());
        Assert.False(feed.GetProperty("hasMore").GetBoolean());
        Assert.Equal(1, feed.GetProperty("page").GetInt32());
        Assert.Equal(10, feed.GetProperty("pageSize").GetInt32());
        Assert.NotEqual(JsonValueKind.Null, feed.GetProperty("nextUpdatedSince").ValueKind);
        Assert.Equal(0, filtered.GetProperty("items").GetArrayLength());
        Assert.Equal((HttpStatusCode)422, tooBig.StatusCode);
        Assert.Equal((HttpStatusCode)422, badStatus.StatusCode);
    }

    [Fact]
    public async Task WithdrawBatch_MovesToTheWithdrawnStage_WithReason_AndMovesTheFeedCursor()
    {
        var (token, _, _) = NewClient("app-withdraw");
        await Arrange(token);
        var created = (await Submit(token, "a-1", Application())).GetProperty("application");
        var before = created.GetProperty("updatedAt").GetDateTime();

        var stageId = AddWithdrawnStage();
        await Task.Delay(20);
        var withdrawn = await WithdrawOne(token, "a-1", "Accepted another offer");
        var again = await WithdrawOne(token, "a-1");
        var feed = await Json(await Send(HttpMethod.Get, $"api/v1/applications?updatedSince={Uri.EscapeDataString(before.AddMilliseconds(1).ToUniversalTime().ToString("O"))}", token));

        Assert.Equal("Updated", withdrawn.GetProperty("status").GetString());
        Assert.Equal("a-1", withdrawn.GetProperty("externalId").GetString());
        var json = withdrawn.GetProperty("application");
        Assert.Equal("Withdrawn", json.GetProperty("status").GetString());
        Assert.Equal("Withdrawn", json.GetProperty("stageKind").GetString());
        Assert.True(json.GetProperty("updatedAt").GetDateTime() > before);
        Assert.Equal("Ignored", again.GetProperty("status").GetString());
        Assert.Equal("Withdrawn", again.GetProperty("application").GetProperty("status").GetString());
        Assert.Equal("a-1", feed.GetProperty("items")[0].GetProperty("externalId").GetString());
        using var tenant = Open();
        var ticket = tenant.Ticket.AsNoTracking().Single(x => x.Id == created.GetProperty("id").GetGuid());
        Assert.Equal(stageId, ticket.CurrentStageId);
        Assert.Contains(tenant.TicketStageTransition.Where(x => x.TicketId == ticket.Id), x => x.Note == "Accepted another offer");
    }

    [Fact]
    public async Task WithdrawBatch_MixedItems_ReportTheirOwnStatus_WithoutStoppingTheRest()
    {
        var (token, _, _) = NewClient("app-wd-mixed");
        await Arrange(token);
        await PutCandidate(token, "c-2", "Sam", "Ng", UniqueEmail());
        AddWithdrawnStage();
        Assert.Equal("Created", (await Submit(token, "a-1", Application())).GetProperty("status").GetString());
        Assert.Equal("Created", (await Submit(token, "a-2", Application(candidate: "c-2"))).GetProperty("status").GetString());
        Assert.Equal("Updated", (await WithdrawOne(token, "a-2")).GetProperty("status").GetString());

        var response = await Send(HttpMethod.Post, "api/v1/applications:withdraw", token, new
        {
            items = new object[]
            {
                new { externalId = "a-1", reason = "Took another job" },
                new { externalId = "a-2" },
                new { externalId = "nope" },
                new { externalId = "a-1" },
                new { externalId = "bad id!" },
            },
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        Assert.Equal(2, json.GetProperty("succeeded").GetInt32());
        Assert.Equal(3, json.GetProperty("failed").GetInt32());
        var items = json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(new[] { "Updated", "Ignored", "Failed", "Failed", "Failed" }, items.Select(x => x.GetProperty("status").GetString()).ToArray());
        Assert.Equal("Withdrawn", items[0].GetProperty("application").GetProperty("status").GetString());
        Assert.Equal("Withdrawn", items[1].GetProperty("application").GetProperty("status").GetString());
        AssertFailed(items[2], "application_not_found", 404);
        AssertFailed(items[3], "duplicate_in_batch", 422);
        AssertFailed(items[4], "validation_failed", 422);
    }

    [Fact]
    public async Task WithdrawBatch_EmptyOrTooLargeEnvelope_Returns422ValidationFailed()
    {
        var (token, _, _) = NewClient("app-wd-limits");

        var empty = await Send(HttpMethod.Post, "api/v1/applications:withdraw", token, new { items = Array.Empty<object>() });
        var missing = await Send(HttpMethod.Post, "api/v1/applications:withdraw", token, new { });
        var big = await Send(HttpMethod.Post, "api/v1/applications:withdraw", token, new
        {
            items = Enumerable.Range(0, 251).Select(i => new { externalId = $"x-{i}" }).ToArray(),
        });

        Assert.Equal((HttpStatusCode)422, empty.StatusCode);
        Assert.Equal((HttpStatusCode)422, missing.StatusCode);
        Assert.Equal((HttpStatusCode)422, big.StatusCode);
        Assert.Equal("validation_failed", (await Json(empty)).GetProperty("code").GetString());
        Assert.Equal("validation_failed", (await Json(big)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task WithdrawBatch_WithoutAToken_Returns401_AndAnUnboundToken403()
    {
        var unbound = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(unbound, _factory.TenantId, null, "t", null);
        var body = new { items = new[] { new { externalId = "a-1" } } };

        var none = await _client.SendAsync(new HttpRequestMessage(HttpMethod.Post, "api/v1/applications:withdraw")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        });
        var unboundResponse = await Send(HttpMethod.Post, "api/v1/applications:withdraw", unbound, body);

        Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, unboundResponse.StatusCode);
        Assert.Equal("token_not_bound_to_client", (await Json(unboundResponse)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task WithdrawBatch_OnAPipelineWithoutAWithdrawnStage_FailsTheItemWith422NoWithdrawnStage()
    {
        Guid pipelineId;
        using (var tenant = Open())
        {
            var pipeline = new TenantEntity.Pipeline { Name = "No withdrawn stage" };
            tenant.Pipeline.Add(pipeline);
            tenant.SaveChanges();
            tenant.PipelineStage.Add(new TenantEntity.PipelineStage { PipelineId = pipeline.Id, Name = "Only", Ordinal = 0, Kind = StageKindConstants.Active, Milestone = StageMilestoneConstants.Applied });
            tenant.SaveChanges();
            pipelineId = pipeline.Id;
        }

        var clientId = _factory.SeedClient("app-nowithdraw", "app-nowithdraw", defaultPipelineId: pipelineId);
        var token = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(token, _factory.TenantId, null, "t", clientId);
        await Arrange(token);
        await Submit(token, "a-1", Application());

        var item = await WithdrawOne(token, "a-1", "x");

        AssertFailed(item, "no_withdrawn_stage", 422);
    }

    // ---------- isolation ----------

    [Fact]
    public async Task AnotherClientsIds_AreTheSame404AsUnknownOnes_OnEveryApplicationRoute()
    {
        var (a, _, _) = NewClient("iso-a");
        var (b, _, _) = NewClient("iso-b");
        await Arrange(a);
        await Arrange(b, job: "b-job", candidate: "b-cand");
        await Submit(a, "a-1", Application());
        AddWithdrawnStage();

        var get = await Send(HttpMethod.Get, "api/v1/applications/a-1", b);
        var unknownGet = await Send(HttpMethod.Get, "api/v1/applications/zzz", b);
        var withdraw = await WithdrawOne(b, "a-1");
        var apply = await Submit(b, "b-1", Application(job: "4821", candidate: "b-cand"));
        var applyWithTheirCandidate = await Submit(b, "b-2", Application(job: "b-job", candidate: "c-1"));

        foreach (var response in new[] { get, unknownGet })
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("application_not_found", (await Json(response)).GetProperty("code").GetString());
        }

        AssertFailed(withdraw, "application_not_found", 404);
        AssertFailed(apply, "job_not_found", 404);
        AssertFailed(applyWithTheirCandidate, "candidate_not_found", 404);
        // ...and A's application is untouched.
        Assert.Equal("InReview", (await Json(await Send(HttpMethod.Get, "api/v1/applications/a-1", a))).GetProperty("status").GetString());
    }

    [Fact]
    public async Task ASharedPerson_ShowsEachClientOnlyItsOwnApplications()
    {
        var (a, _, _) = NewClient("share-a");
        var (b, _, _) = NewClient("share-b");
        var email = UniqueEmail();
        await Arrange(a, email: email);
        await Arrange(b, email: email);
        await Submit(a, "a-1", Application());
        await Submit(b, "b-1", Application());

        var forA = await Json(await Send(HttpMethod.Get, "api/v1/candidates/c-1", a));
        var forB = await Json(await Send(HttpMethod.Get, "api/v1/candidates/c-1", b));

        Assert.Equal("a-1", Assert.Single(forA.GetProperty("applications").EnumerateArray()).GetProperty("externalId").GetString());
        Assert.Equal("b-1", Assert.Single(forB.GetProperty("applications").EnumerateArray()).GetProperty("externalId").GetString());
    }

    [Fact]
    public async Task ARecruitersOrCareerSiteTicket_IsNeverVisible()
    {
        var (token, _, _) = NewClient("staff-ticket");
        await Arrange(token);
        Guid staffTicket;
        using (var tenant = Open())
        {
            var candidateId = tenant.ExternalReference.Single(x => x.IntegrationClient!.Slug == "staff-ticket" && x.EntityType == ExternalEntityTypeConstants.Candidate).LocalId;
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

        var byTicketId = await Send(HttpMethod.Get, $"api/v1/applications/{staffTicket}", token);
        var feed = await Json(await Send(HttpMethod.Get, "api/v1/applications", token));
        var candidate = await Json(await Send(HttpMethod.Get, "api/v1/candidates/c-1", token));

        Assert.Equal(HttpStatusCode.NotFound, byTicketId.StatusCode);
        Assert.Equal(0, feed.GetProperty("items").GetArrayLength());
        Assert.Equal(0, candidate.GetProperty("applications").GetArrayLength());
    }

    // ---------- auth ----------

    [Fact]
    public async Task NoToken_UnboundToken_AndInactiveClient_AreRefused()
    {
        var unbound = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(unbound, _factory.TenantId, null, "legacy", integrationClientId: null);
        var clientId = _factory.SeedClient("app-inactive", "app-inactive", isActive: false);
        var inactive = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(inactive, _factory.TenantId, null, "t", clientId);

        var none = await _client.GetAsync("api/v1/applications");
        var unboundResponse = await PostOne(unbound, "api/v1/applications:batch", "a-1", Application());
        var inactiveResponse = await Send(HttpMethod.Get, "api/v1/applications", inactive);

        Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, unboundResponse.StatusCode);
        Assert.Equal("token_not_bound_to_client", (await Json(unboundResponse)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, inactiveResponse.StatusCode);
        Assert.Equal("integration_client_inactive", (await Json(inactiveResponse)).GetProperty("code").GetString());
    }

    // ---------- audit ----------

    [Fact]
    public async Task Writes_AreAuditedWithTheTokenAndTheClientAsActor()
    {
        var (token, tokenId, clientId) = NewClient("app-audit");
        await Arrange(token);
        AddWithdrawnStage();

        var created = (await Submit(token, "a-1", Application())).GetProperty("application");
        Assert.Equal("Updated", (await WithdrawOne(token, "a-1")).GetProperty("status").GetString());
        var ticketId = created.GetProperty("id").GetGuid();

        using var tenant = Open();
        var entries = tenant.AuditEntry.AsNoTracking().Where(x => x.ActorIntegrationClientId == clientId).ToList();
        Assert.Contains(entries, e => e.SubjectType == AuditSubjectTypeConstants.Ticket && e.SubjectId == ticketId && e.Action == AuditActionConstants.Create);
        Assert.Contains(entries, e => e.SubjectType == AuditSubjectTypeConstants.ExternalReference && e.Action == AuditActionConstants.Create);
        Assert.All(entries, e =>
        {
            Assert.Equal(tokenId, e.ActorApiTokenId);
            Assert.Null(e.ActorUserId);
            Assert.True(AuditEntryHasher.Verifies(e));
        });
    }

    // ---------- automations (owner decision 2026-09-29) ----------

    [Fact]
    public async Task NoAutomationFires_ForAnApplicationOrItsWithdrawal_EvenWithEveryTriggerConfigured()
    {
        var (token, _, _) = NewClient("app-noauto");
        AddWithdrawnStage();
        using (var tenant = Open())
        {
            var company = tenant.Company.FirstOrDefault();
            if (company == null)
            {
                company = new TenantEntity.Company { Name = "Acme" };
                tenant.Company.Add(company);
            }

            company.AutomationsEnabled = true;
            foreach (var kind in Enum.GetValues<AutomationTriggerKindConstants>())
            {
                var rule = new TenantEntity.AutomationRule { Name = $"noauto-{kind}", TriggerKind = kind, IsActive = true, TriggerDays = kind == AutomationTriggerKindConstants.DaysInStageAtLeast ? 0 : null };
                tenant.AutomationRule.Add(rule);
                tenant.SaveChanges();
                tenant.AutomationAction.Add(new TenantEntity.AutomationAction
                {
                    AutomationRuleId = rule.Id, ActionKind = AutomationActionKindConstants.AddNote, Ordinal = 0,
                    Config = new TenantEntity.AutomationActionConfig { Value = "automated note" },
                });
            }

            tenant.SaveChanges();
        }

        await Arrange(token);
        Assert.Equal("Created", (await Submit(token, "a-1", Application())).GetProperty("status").GetString());
        Assert.Equal("Updated", (await WithdrawOne(token, "a-1", "changed my mind")).GetProperty("status").GetString());

        using var check = Open();
        Assert.Equal(0, check.AutomationRun.Count());
        Assert.Equal(0, check.CandidateNote.Count());
    }

    // ---------- /applications:batch ----------

    private static object BatchApplication(string externalId, string candidate = "c-1", string job = "4821", object? inlineCandidate = null, string? coverLetter = null, string? source = null)
        => new { externalId, candidateExternalId = inlineCandidate == null ? candidate : null, candidate = inlineCandidate, jobExternalId = job, coverLetter, source };

    private static object InlineCandidate(string externalId, string? email = null)
        => new { externalId, firstName = "Eli", lastName = "Park", email = email ?? UniqueEmail() };

    [Fact]
    public async Task Batch_Returns200WithOneResultPerItemInOrder_AndTheApplicationsAreThere()
    {
        var (token, _, _) = NewClient("app-batch-ok");
        await Arrange(token);
        await PutCandidate(token, "c-2", "Sam", "Ng", UniqueEmail());

        var response = await Send(HttpMethod.Post, "api/v1/applications:batch", token, new
        {
            items = new[]
            {
                BatchApplication("b-1", "c-1", coverLetter: "First", source: "Indeed"),
                BatchApplication("b-2", "c-2"),
                BatchApplication("b-3", inlineCandidate: InlineCandidate("c-3")),
            },
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        Assert.Equal(3, json.GetProperty("succeeded").GetInt32());
        Assert.Equal(0, json.GetProperty("failed").GetInt32());
        var items = json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(new[] { "b-1", "b-2", "b-3" }, items.Select(x => x.GetProperty("externalId").GetString()).ToArray());
        Assert.All(items, x => Assert.Equal("Created", x.GetProperty("status").GetString()));
        Assert.All(items, x => Assert.True(x.GetProperty("application").GetProperty("created").GetBoolean()));
        Assert.Equal("c-3", items[2].GetProperty("application").GetProperty("candidateExternalId").GetString());
        Assert.Equal("InReview", items[0].GetProperty("application").GetProperty("status").GetString());

        var fetched = await Json(await Send(HttpMethod.Get, "api/v1/applications/b-2", token));
        Assert.Equal(items[1].GetProperty("application").GetProperty("id").GetGuid(), fetched.GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, "api/v1/candidates/c-3", token)).StatusCode);

        using var tenant = Open();
        Assert.Equal("Indeed", tenant.Ticket.Single(x => x.Id == items[0].GetProperty("application").GetProperty("id").GetGuid()).Source!.Split(" / ")[1]);
    }

    [Fact]
    public async Task Batch_ReplayAndFailedItems_ReportTheirOwnStatus_WithoutStoppingTheRest()
    {
        var (token, _, _) = NewClient("app-batch-mixed");
        await Arrange(token);
        var first = (await Submit(token, "a-1", Application())).GetProperty("application");

        var response = await Send(HttpMethod.Post, "api/v1/applications:batch", token, new
        {
            items = new[]
            {
                BatchApplication("a-1"),
                BatchApplication("a-2"),
                BatchApplication("a-3", "c-1", job: "nope"),
                BatchApplication("a-1", "c-1"),
                BatchApplication("a-4", inlineCandidate: InlineCandidate("c-4")),
            },
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        Assert.Equal(2, json.GetProperty("succeeded").GetInt32());
        Assert.Equal(3, json.GetProperty("failed").GetInt32());
        var items = json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(new[] { "Ignored", "Failed", "Failed", "Failed", "Created" }, items.Select(x => x.GetProperty("status").GetString()).ToArray());
        Assert.False(items[0].GetProperty("application").GetProperty("created").GetBoolean());
        Assert.Equal(first.GetProperty("id").GetGuid(), items[0].GetProperty("application").GetProperty("id").GetGuid());
        Assert.Equal("duplicate_application", items[1].GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(409, items[1].GetProperty("error").GetProperty("status").GetInt32());
        Assert.Equal("job_not_found", items[2].GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(404, items[2].GetProperty("error").GetProperty("status").GetInt32());
        Assert.Equal("duplicate_in_batch", items[3].GetProperty("error").GetProperty("code").GetString());
        Assert.False(items[1].TryGetProperty("application", out var none) && none.ValueKind != JsonValueKind.Null);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "api/v1/applications/a-2", token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, "api/v1/applications/a-4", token)).StatusCode);
    }

    [Fact]
    public async Task Batch_AnotherClientsApplicationWithTheSameExternalId_IsNotTouched()
    {
        var (owner, _, _) = NewClient("app-batch-own-a");
        var (other, _, _) = NewClient("app-batch-own-b");
        await Arrange(owner);
        await Arrange(other);
        var theirs = (await Submit(owner, "shared-1", Application())).GetProperty("application");

        var response = await Send(HttpMethod.Post, "api/v1/applications:batch", other, new { items = new[] { BatchApplication("shared-1") } });

        var created = (await Json(response)).GetProperty("items")[0];
        Assert.Equal("Created", created.GetProperty("status").GetString());
        Assert.NotEqual(theirs.GetProperty("id").GetGuid(), created.GetProperty("application").GetProperty("id").GetGuid());
        Assert.Equal(theirs.GetProperty("id").GetGuid(), (await Json(await Send(HttpMethod.Get, "api/v1/applications/shared-1", owner))).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Batch_EmptyOrTooLargeEnvelope_Returns422ValidationFailed()
    {
        var (token, _, _) = NewClient("app-batch-limits");
        await Arrange(token);

        var empty = await Send(HttpMethod.Post, "api/v1/applications:batch", token, new { items = Array.Empty<object>() });
        var missing = await Send(HttpMethod.Post, "api/v1/applications:batch", token, new { });
        var big = await Send(HttpMethod.Post, "api/v1/applications:batch", token, new
        {
            items = Enumerable.Range(0, 251).Select(i => BatchApplication($"x-{i}", inlineCandidate: InlineCandidate($"c-x{i}"))).ToArray(),
        });

        Assert.Equal((HttpStatusCode)422, empty.StatusCode);
        Assert.Equal((HttpStatusCode)422, missing.StatusCode);
        Assert.Equal((HttpStatusCode)422, big.StatusCode);
        Assert.Equal("validation_failed", (await Json(empty)).GetProperty("code").GetString());
        Assert.Equal("validation_failed", (await Json(big)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "api/v1/applications/x-0", token)).StatusCode);
    }

    [Fact]
    public async Task Batch_Exactly250Items_Returns200()
    {
        var (token, _, _) = NewClient("app-batch-250");
        await Arrange(token);

        var response = await Send(HttpMethod.Post, "api/v1/applications:batch", token, new
        {
            items = Enumerable.Range(0, 250).Select(i => BatchApplication($"x-{i}", inlineCandidate: InlineCandidate($"c-x{i}"))).ToArray(),
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        Assert.Equal(250, json.GetProperty("succeeded").GetInt32());
        Assert.Equal(250, json.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Batch_WithoutAToken_Returns401()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/applications:batch")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { items = new[] { BatchApplication("b-1") } }), Encoding.UTF8, "application/json"),
        };

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Batch_UnboundLegacyToken_Returns403TokenNotBoundToClient()
    {
        var token = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(token, _factory.TenantId, null, "t", null);

        var response = await Send(HttpMethod.Post, "api/v1/applications:batch", token, new { items = new[] { BatchApplication("b-1") } });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("token_not_bound_to_client", (await Json(response)).GetProperty("code").GetString());
    }

    // ---------- documentation ----------

    [Fact]
    public async Task Swagger_DocumentsTheApplicationRoutes()
    {
        var response = await _client.GetAsync("swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var paths = (await Json(response)).GetProperty("paths");
        var application = paths.GetProperty("/api/v1/applications/{externalId}");
        Assert.True(application.TryGetProperty("get", out _));
        Assert.False(application.TryGetProperty("put", out _));
        Assert.False(application.TryGetProperty("delete", out _));
        Assert.True(paths.GetProperty("/api/v1/applications").TryGetProperty("get", out _));
        Assert.False(paths.TryGetProperty("/api/v1/applications/{externalId}/withdraw", out _));
        Assert.True(paths.GetProperty("/api/v1/applications:batch").TryGetProperty("post", out _));
        Assert.True(paths.GetProperty("/api/v1/applications:withdraw").TryGetProperty("post", out _));
    }
}
