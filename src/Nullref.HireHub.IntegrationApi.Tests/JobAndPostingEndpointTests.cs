using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>
/// Chunk 46c against the real IntegrationApi pipeline: /jobs (batch-only writes: create / replace / stale / isolation, read by GET), /postings
/// (opt-in 403, visibility, questions) and /company, including the ProblemDetails codes.
/// </summary>
public class JobAndPostingEndpointTests : IClassFixture<IntegrationApiFactory>
{
    private readonly IntegrationApiFactory _factory;
    private readonly HttpClient _client;

    public JobAndPostingEndpointTests(IntegrationApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private string TokenFor(Guid? clientId)
    {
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

    private static object JobBody(string title = "Travel PT", string status = "Open", bool post = false, object? compensation = null, string? externalUrl = null, DateTime? sourceUpdatedAt = null)
        => new
        {
            title,
            summary = "13-week contract",
            description = "Plain text",
            location = "Austin, TX",
            status,
            postToCareerSite = post,
            compensation,
            externalUrl = externalUrl ?? (post ? "https://board.example/jobs/1" : null),
            sourceUpdatedAt,
        };

    private static readonly object Comp = new { min = 2100, max = 2400, currency = "USD", period = "Weekly" };

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    /// <summary>Writes ONE job through <c>POST /jobs:batch</c> (the only job write route) and returns the item's result; the call itself must be a 200.</summary>
    private async Task<JsonElement> PutJob(string token, string externalId, object body)
    {
        var response = await PostJobs(token, externalId, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        Assert.Equal(1, json.GetProperty("items").GetArrayLength());
        return json.GetProperty("items")[0];
    }

    private Task<HttpResponseMessage> PostJobs(string token, string externalId, object body)
    {
        var item = JsonSerializer.SerializeToNode(body)!.AsObject();
        item["externalId"] = externalId;
        return Send(HttpMethod.Post, "api/v1/jobs:batch", token, new JsonObject { ["items"] = new JsonArray(item) }.ToJsonString());
    }

    private Guid SeedPostedNativeJob(bool confidential = false, string title = "Native")
    {
        using var tenant = TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);
        var job = new DataStorage.TenantDataContext.Entity.Job
        {
            Title = title,
            PipelineId = tenant.Pipeline.Single(x => x.IsDefault).Id,
            IsPosted = true,
            IsOpen = true,
            IsConfidential = confidential,
            PostedAt = DateTime.UtcNow,
        };
        tenant.Job.Add(job);
        tenant.SaveChanges();
        return job.Id;
    }

    // ---------- /jobs ----------

    [Fact]
    public async Task Batch_OneNewJob_IsCreated_AndTheSameIdAgainIsUpdated()
    {
        var token = TokenFor(_factory.SeedClient("put-a", "Put A"));

        var created = await PutJob(token, "ext-1", JobBody());
        var replaced = await PutJob(token, "ext-1", JobBody(title: "Renamed"));

        Assert.Equal("Created", created.GetProperty("status").GetString());
        Assert.Equal("ext-1", created.GetProperty("externalId").GetString());
        Assert.True(created.GetProperty("job").GetProperty("created").GetBoolean());
        Assert.Equal("Updated", replaced.GetProperty("status").GetString());
        var job = replaced.GetProperty("job");
        Assert.Equal("Renamed", job.GetProperty("title").GetString());
        Assert.Equal("Open", job.GetProperty("status").GetString());
        Assert.Equal("ext-1", job.GetProperty("externalId").GetString());
        Assert.True(job.GetProperty("applied").GetBoolean());
        Assert.False(job.GetProperty("created").GetBoolean());
        Assert.Equal("Renamed", (await Json(await Send(HttpMethod.Get, "api/v1/jobs/ext-1", token))).GetProperty("title").GetString());
    }

    [Fact]
    public async Task SingleJobWriteRoute_DoesNotExist_PutIsNotAllowed()
    {
        var token = TokenFor(_factory.SeedClient("put-gone", "Put Gone"));

        var response = await Send(HttpMethod.Put, "api/v1/jobs/ext-1", token, JobBody());

        Assert.True(response.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotFound, $"PUT /jobs/{{externalId}} answered {(int)response.StatusCode}");
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "api/v1/jobs/ext-1", token)).StatusCode);
    }

    [Fact]
    public async Task Batch_StalePayload_IsIgnored_WithAppliedFalse()
    {
        var token = TokenFor(_factory.SeedClient("stale-a", "Stale A"));
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        await PutJob(token, "ext-1", JobBody(title: "Newer", sourceUpdatedAt: t));

        var stale = await PutJob(token, "ext-1", JobBody(title: "Older", sourceUpdatedAt: t.AddHours(-1)));

        Assert.Equal("Ignored", stale.GetProperty("status").GetString());
        var job = stale.GetProperty("job");
        Assert.False(job.GetProperty("applied").GetBoolean());
        Assert.Equal("Newer", job.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Get_AnotherClientsJob_Returns404JobNotFound_IdenticalToAnUnknownOne()
    {
        var owner = TokenFor(_factory.SeedClient("own-a", "Own A"));
        var other = TokenFor(_factory.SeedClient("own-b", "Own B"));
        await PutJob(owner, "private-1", JobBody());

        var foreign = await Send(HttpMethod.Get, "api/v1/jobs/private-1", other);
        var unknown = await Send(HttpMethod.Get, "api/v1/jobs/never-existed", other);

        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("job_not_found", (await Json(foreign)).GetProperty("code").GetString());
        Assert.Equal("job_not_found", (await Json(unknown)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Batch_InvalidItem_FailsWith422ValidationFailed_InsideA200()
    {
        var token = TokenFor(_factory.SeedClient("val-a", "Val A"));

        var item = await PutJob(token, "ext-1", JobBody(title: "", status: "Open"));

        Assert.Equal("Failed", item.GetProperty("status").GetString());
        Assert.Equal("validation_failed", item.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(422, item.GetProperty("error").GetProperty("status").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "api/v1/jobs/ext-1", token)).StatusCode);
    }

    [Fact]
    public async Task Batch_BadStatusValue_Returns422WithValidationFailedCode()
    {
        var token = TokenFor(_factory.SeedClient("val-b", "Val B"));

        var response = await PostJobs(token, "ext-1", JobBody(status: "Nonsense"));

        Assert.Equal((HttpStatusCode)422, response.StatusCode);
        Assert.Equal("validation_failed", (await Json(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Batch_InvalidExternalId_FailsThatItemWith422()
    {
        var token = TokenFor(_factory.SeedClient("val-c", "Val C"));

        var item = await PutJob(token, "bad id", JobBody());

        Assert.Equal("Failed", item.GetProperty("status").GetString());
        Assert.Equal(422, item.GetProperty("error").GetProperty("status").GetInt32());
        Assert.Equal("validation_failed", item.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task List_ReturnsOnlyTheCallersJobs_WithFeedEnvelope()
    {
        var a = TokenFor(_factory.SeedClient("list-a", "List A"));
        var b = TokenFor(_factory.SeedClient("list-b", "List B"));
        await PutJob(a, "a-1", JobBody());
        await PutJob(a, "a-2", JobBody());
        await PutJob(b, "b-1", JobBody());

        var response = await Send(HttpMethod.Get, "api/v1/jobs?pageSize=1&page=1", a);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await Json(response);
        Assert.Equal(2, body.GetProperty("totalItems").GetInt32());
        Assert.True(body.GetProperty("hasMore").GetBoolean());
        Assert.Equal(1, body.GetProperty("items").GetArrayLength());
        Assert.StartsWith("a-", body.GetProperty("items")[0].GetProperty("externalId").GetString());
        Assert.True(body.TryGetProperty("nextUpdatedSince", out _));
    }

    [Fact]
    public async Task List_PageSizeOverTheMax_Returns422()
    {
        var token = TokenFor(_factory.SeedClient("list-c", "List C"));

        var response = await Send(HttpMethod.Get, "api/v1/jobs?pageSize=500", token);

        Assert.Equal((HttpStatusCode)422, response.StatusCode);
    }

    [Fact]
    public async Task PostedJob_ReturnsCareerSiteUrl_FromTheConfiguredBaseUrlAndTenantSlug()
    {
        var token = TokenFor(_factory.SeedClient("url-a", "Url A"));

        var item = await PutJob(token, "ext-1", JobBody(post: true, compensation: Comp));

        Assert.Equal("Created", item.GetProperty("status").GetString());
        var body = item.GetProperty("job");
        Assert.True(body.GetProperty("isPosted").GetBoolean());
        Assert.StartsWith("https://hirehub.example/careers/acme", body.GetProperty("careerSiteUrl").GetString());
    }

    [Fact]
    public async Task Jobs_UnboundLegacyToken_Returns403TokenNotBoundToClient()
    {
        var token = TokenFor(null);

        var response = await PostJobs(token, "ext-1", JobBody());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("token_not_bound_to_client", (await Json(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Jobs_WithoutAToken_Returns401()
    {
        var response = await _client.GetAsync("api/v1/jobs");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------- /jobs:batch ----------

    private static object BatchItem(string externalId, string title = "Travel PT", string? status = "Open", bool post = false, object? compensation = null,
        string? recruiter = null, DateTime? sourceUpdatedAt = null)
        => new
        {
            externalId,
            title,
            summary = "13-week contract",
            location = "Austin, TX",
            status,
            postToCareerSite = post,
            compensation,
            externalUrl = post ? "https://board.example/jobs/1" : null,
            externalRecruiterUserId = recruiter,
            sourceUpdatedAt,
        };

    [Fact]
    public async Task Batch_Returns200WithOneResultPerItemInOrder_AndTheJobsAreThere()
    {
        var token = TokenFor(_factory.SeedClient("jb-ok", "Jb Ok"));
        var body = new
        {
            items = new[] { BatchItem("b-1", "First"), BatchItem("b-2", "Second", post: true, compensation: Comp), BatchItem("b-3", "Third", status: "OnHold") },
        };

        var response = await Send(HttpMethod.Post, "api/v1/jobs:batch", token, body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        Assert.Equal(3, json.GetProperty("succeeded").GetInt32());
        Assert.Equal(0, json.GetProperty("failed").GetInt32());
        var items = json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(new[] { "b-1", "b-2", "b-3" }, items.Select(x => x.GetProperty("externalId").GetString()).ToArray());
        Assert.All(items, x => Assert.Equal("Created", x.GetProperty("status").GetString()));
        Assert.All(items, x => Assert.True(x.GetProperty("job").GetProperty("created").GetBoolean()));
        Assert.True(items[1].GetProperty("job").GetProperty("isPosted").GetBoolean());
        Assert.Equal("OnHold", items[2].GetProperty("job").GetProperty("status").GetString());

        var fetched = await Json(await Send(HttpMethod.Get, "api/v1/jobs/b-2", token));
        Assert.Equal("Second", fetched.GetProperty("title").GetString());
        Assert.Equal(items[1].GetProperty("job").GetProperty("id").GetGuid(), fetched.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Batch_ReplaceStaleAndFailedItems_ReportTheirOwnStatus_WithoutStoppingTheRest()
    {
        var token = TokenFor(_factory.SeedClient("jb-mixed", "Jb Mixed"));
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        await PutJob(token, "old-1", JobBody(title: "Newer", sourceUpdatedAt: t));
        await PutJob(token, "old-2", JobBody(title: "Before"));

        var response = await Send(HttpMethod.Post, "api/v1/jobs:batch", token, new
        {
            items = new[]
            {
                BatchItem("old-1", "Older", sourceUpdatedAt: t.AddHours(-1)),
                BatchItem("old-2", "After"),
                BatchItem("new-1", "No status", status: null),
                BatchItem("new-2", "Posting", post: true),
                BatchItem("old-2", "Again"),
                BatchItem("new-3", "Ghost", recruiter: "nobody"),
                BatchItem("new-4", "Fine"),
            },
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        Assert.Equal(4, json.GetProperty("succeeded").GetInt32());
        Assert.Equal(3, json.GetProperty("failed").GetInt32());
        var items = json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(new[] { "Ignored", "Updated", "Failed", "Created", "Failed", "Failed", "Created" }, items.Select(x => x.GetProperty("status").GetString()).ToArray());
        Assert.False(items[0].GetProperty("job").GetProperty("applied").GetBoolean());
        Assert.Equal("Newer", items[0].GetProperty("job").GetProperty("title").GetString());
        Assert.Equal("After", items[1].GetProperty("job").GetProperty("title").GetString());
        Assert.Equal("validation_failed", items[2].GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(422, items[2].GetProperty("error").GetProperty("status").GetInt32());
        Assert.False(items[2].TryGetProperty("job", out var noJob) && noJob.ValueKind != JsonValueKind.Null);
        Assert.Equal("duplicate_in_batch", items[4].GetProperty("error").GetProperty("code").GetString());
        Assert.Equal("user_not_found", items[5].GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "api/v1/jobs/new-1", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "api/v1/jobs/new-3", token)).StatusCode);
        Assert.Equal("After", (await Json(await Send(HttpMethod.Get, "api/v1/jobs/old-2", token))).GetProperty("title").GetString());
    }

    [Fact]
    public async Task Batch_AnotherClientsJobWithTheSameExternalId_IsNotTouched()
    {
        var owner = TokenFor(_factory.SeedClient("jb-own-a", "Jb Own A"));
        var other = TokenFor(_factory.SeedClient("jb-own-b", "Jb Own B"));
        await PutJob(owner, "shared-1", JobBody(title: "Owner's"));

        var response = await Send(HttpMethod.Post, "api/v1/jobs:batch", other, new { items = new[] { BatchItem("shared-1", "Other's") } });

        var created = (await Json(response)).GetProperty("items")[0];
        Assert.Equal("Created", created.GetProperty("status").GetString());
        Assert.Equal("Owner's", (await Json(await Send(HttpMethod.Get, "api/v1/jobs/shared-1", owner))).GetProperty("title").GetString());
        Assert.Equal("Other's", (await Json(await Send(HttpMethod.Get, "api/v1/jobs/shared-1", other))).GetProperty("title").GetString());
    }

    [Fact]
    public async Task Batch_EmptyOrTooLargeEnvelope_Returns422ValidationFailed()
    {
        var token = TokenFor(_factory.SeedClient("jb-limits", "Jb Limits"));

        var empty = await Send(HttpMethod.Post, "api/v1/jobs:batch", token, new { items = Array.Empty<object>() });
        var missing = await Send(HttpMethod.Post, "api/v1/jobs:batch", token, new { });
        var big = await Send(HttpMethod.Post, "api/v1/jobs:batch", token, new
        {
            items = Enumerable.Range(0, 251).Select(i => BatchItem($"x-{i}")).ToArray(),
        });

        Assert.Equal((HttpStatusCode)422, empty.StatusCode);
        Assert.Equal((HttpStatusCode)422, missing.StatusCode);
        Assert.Equal((HttpStatusCode)422, big.StatusCode);
        Assert.Equal("validation_failed", (await Json(empty)).GetProperty("code").GetString());
        Assert.Equal("validation_failed", (await Json(big)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "api/v1/jobs/x-0", token)).StatusCode);
    }

    [Fact]
    public async Task Batch_Exactly250Items_Returns200()
    {
        var token = TokenFor(_factory.SeedClient("jb-250", "Jb 250"));

        var response = await Send(HttpMethod.Post, "api/v1/jobs:batch", token, new
        {
            items = Enumerable.Range(0, 250).Select(i => BatchItem($"x-{i}")).ToArray(),
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        Assert.Equal(250, json.GetProperty("succeeded").GetInt32());
        Assert.Equal(250, json.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Batch_WithoutAToken_Returns401()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/jobs:batch")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { items = new[] { BatchItem("b-1") } }), Encoding.UTF8, "application/json"),
        };

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Batch_UnboundLegacyToken_Returns403TokenNotBoundToClient()
    {
        var token = TokenFor(null);

        var response = await Send(HttpMethod.Post, "api/v1/jobs:batch", token, new { items = new[] { BatchItem("b-1") } });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("token_not_bound_to_client", (await Json(response)).GetProperty("code").GetString());
    }

    // ---------- /postings ----------

    [Fact]
    public async Task Postings_WithoutOptIn_Returns403PostingsNotEnabled_OnEveryRoute()
    {
        var token = TokenFor(_factory.SeedClient("post-off", "Post Off"));
        var job = SeedPostedNativeJob();

        foreach (var url in new[] { "api/v1/postings", $"api/v1/postings/{job}", $"api/v1/postings/{job}/questions" })
        {
            var response = await Send(HttpMethod.Get, url, token);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("postings_not_enabled", (await Json(response)).GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task Postings_WithOptIn_ListGetAndQuestions_Work_AndHideConfidentialJobs()
    {
        var token = TokenFor(_factory.SeedClient("post-on", "Post On", canReadPostings: true));
        var visible = SeedPostedNativeJob(title: "Visible for boards");
        var secret = SeedPostedNativeJob(confidential: true, title: "Secret");

        var list = await Json(await Send(HttpMethod.Get, "api/v1/postings", token));
        var get = await Send(HttpMethod.Get, $"api/v1/postings/{visible}", token);
        var questions = await Send(HttpMethod.Get, $"api/v1/postings/{visible}/questions", token);
        var hidden = await Send(HttpMethod.Get, $"api/v1/postings/{secret}", token);

        var ids = list.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(visible, ids);
        Assert.DoesNotContain(secret, ids);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal("Visible for boards", (await Json(get)).GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.OK, questions.StatusCode);
        Assert.Equal(JsonValueKind.Array, (await Json(questions)).ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Equal("job_not_found", (await Json(hidden)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Postings_ShowAClientsOwnJobAsOwnedByYou_ToThatClientOnly()
    {
        var ownerId = _factory.SeedClient("own-post-a", "Own Post A", canReadPostings: true);
        var owner = TokenFor(ownerId);
        var other = TokenFor(_factory.SeedClient("own-post-b", "Own Post B", canReadPostings: true));
        var put = (await PutJob(owner, "mine-1", JobBody(post: true, compensation: Comp))).GetProperty("job");
        var id = put.GetProperty("id").GetGuid();

        var asOwner = await Json(await Send(HttpMethod.Get, $"api/v1/postings/{id}", owner));
        var asOther = await Json(await Send(HttpMethod.Get, $"api/v1/postings/{id}", other));

        Assert.True(asOwner.GetProperty("ownedByYou").GetBoolean());
        Assert.Equal("mine-1", asOwner.GetProperty("externalId").GetString());
        Assert.False(asOther.GetProperty("ownedByYou").GetBoolean());
        Assert.True(asOther.GetProperty("externalId").ValueKind is JsonValueKind.Null || !asOther.TryGetProperty("externalId", out _));
    }

    [Fact]
    public async Task Postings_UnboundToken_Returns403TokenNotBound()
    {
        var response = await Send(HttpMethod.Get, "api/v1/postings", TokenFor(null));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("token_not_bound_to_client", (await Json(response)).GetProperty("code").GetString());
    }

    // ---------- /company ----------

    [Fact]
    public async Task Company_IsOpenToEveryBoundClient_WithoutTheOptIn()
    {
        var token = TokenFor(_factory.SeedClient("comp-a", "Comp A"));

        var response = await Send(HttpMethod.Get, "api/v1/company", token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await Json(response);
        Assert.True(body.TryGetProperty("name", out _));
        Assert.StartsWith("https://hirehub.example/careers/acme", body.GetProperty("careerSiteUrl").GetString());
    }

    [Fact]
    public async Task Company_UnboundToken_Returns403()
    {
        var response = await Send(HttpMethod.Get, "api/v1/company", TokenFor(null));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
