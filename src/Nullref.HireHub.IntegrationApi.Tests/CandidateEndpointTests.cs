using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Nullref.HireHub.DataStorage.Domain.Types;
using Nullref.HireHub.Services.Core.Features.Audit.Utilities;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>
/// Chunk 46d against the real IntegrationApi pipeline. Candidates are written ONLY in batches: <c>POST /candidates:batch</c> (create / update /
/// stale / email conflict), <c>POST /candidates:resumes</c> (multipart, type, size per item), <c>POST /candidates:unlink</c>; <c>GET /candidates/{externalId}</c>
/// is the one read. Also client isolation (client B using client A's ids always gets candidate_not_found) and the audit trail's machine actor.
/// </summary>
public class CandidateEndpointTests : IClassFixture<IntegrationApiFactory>
{
    private const string BatchRoute = "api/v1/candidates:batch";
    private const string UnlinkRoute = "api/v1/candidates:unlink";
    private const string ResumesRoute = "api/v1/candidates:resumes";

    private readonly IntegrationApiFactory _factory;
    private readonly HttpClient _client;

    public CandidateEndpointTests(IntegrationApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private (string Token, Guid TokenId, Guid ClientId) NewClient(string slug, bool active = true)
    {
        var clientId = _factory.SeedClient(slug, slug, isActive: active);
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

    /// <summary>Posts ONE candidate (the body plus its <c>externalId</c>) to <c>POST /candidates:batch</c>; the response is the whole envelope.</summary>
    private Task<HttpResponseMessage> PostCandidate(string token, string externalId, object body)
    {
        var item = JsonSerializer.SerializeToNode(body)!.AsObject();
        item["externalId"] = externalId;
        return Send(HttpMethod.Post, BatchRoute, token, new JsonObject { ["items"] = new JsonArray(item) }.ToJsonString());
    }

    /// <summary>Writes ONE candidate through the batch route (the only write route) and returns the item's result; the call itself must be a 200.</summary>
    private async Task<JsonElement> PutCandidate(string token, string externalId, object body) => await OnlyItem(await PostCandidate(token, externalId, body));

    private static async Task<JsonElement> OnlyItem(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        Assert.Equal(1, json.GetProperty("items").GetArrayLength());
        return json.GetProperty("items")[0];
    }

    private async Task<JsonElement> UnlinkOne(string token, string externalId)
        => await OnlyItem(await Send(HttpMethod.Post, UnlinkRoute, token, new { items = new[] { new { externalId } } }));

    private Task<HttpResponseMessage> UploadResumes(string token, string[] externalIds, (byte[] Bytes, string FileName, string ContentType)[] files, string filesPartName = "files")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, ResumesRoute);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var content = new MultipartFormDataContent();
        foreach (var externalId in externalIds)
            content.Add(new StringContent(externalId), "externalIds");
        foreach (var (bytes, fileName, contentType) in files)
        {
            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            content.Add(file, filesPartName, fileName);
        }

        request.Content = content;
        return _client.SendAsync(request);
    }

    /// <summary>Uploads ONE resume through <c>POST /candidates:resumes</c>; returns the item result (the call itself must be a 200).</summary>
    private async Task<JsonElement> UploadResume(string token, string externalId, byte[] bytes, string fileName = "resume.pdf", string contentType = "application/pdf")
        => await OnlyItem(await UploadResumes(token, [externalId], [(bytes, fileName, contentType)]));

    private static object Candidate(string email, string first = "Dana", string last = "Reyes", string? phone = "+15125550100", DateTime? sourceUpdatedAt = null)
        => new { firstName = first, lastName = last, email, phone, sourceUpdatedAt };

    private static string UniqueEmail() => $"{Guid.NewGuid():N}@example.com";

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static void AssertFailed(JsonElement item, string code, int status)
    {
        Assert.Equal("Failed", item.GetProperty("status").GetString());
        Assert.Equal(code, item.GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(status, item.GetProperty("error").GetProperty("status").GetInt32());
        Assert.False(item.TryGetProperty("candidate", out var candidate) && candidate.ValueKind != JsonValueKind.Null);
    }

    private TenantDataContextType Open() => TenantDataContextType.Create(_factory.TenantOptions, _factory.TenantId);

    // ---------- upsert ----------

    [Fact]
    public async Task Batch_NewCandidate_IsCreatedWithTheSpecShape_AndTheSameIdAgainIsUpdated()
    {
        var (token, _, _) = NewClient("cand-shape");
        var email = UniqueEmail();

        var response = await PostCandidate(token, "c-99812", Candidate(email));
        var created = await OnlyItem(response);
        var updated = await PutCandidate(token, "c-99812", Candidate(email, first: "Danielle"));

        Assert.Equal("Created", created.GetProperty("status").GetString());
        Assert.Equal("c-99812", created.GetProperty("externalId").GetString());
        var body = created.GetProperty("candidate");
        Assert.Equal("c-99812", body.GetProperty("externalId").GetString());
        Assert.NotEqual(Guid.Empty, body.GetProperty("candidateId").GetGuid());
        Assert.True(body.GetProperty("created").GetBoolean());
        Assert.False(body.GetProperty("matchedExisting").GetBoolean());
        Assert.True(body.GetProperty("applied").GetBoolean());
        Assert.False(body.GetProperty("hasResume").GetBoolean());
        Assert.True(body.TryGetProperty("updatedAt", out _));
        Assert.True(body.TryGetProperty("resumeFileName", out _));
        var envelope = await Json(response);
        Assert.Equal(1, envelope.GetProperty("succeeded").GetInt32());
        Assert.Equal(0, envelope.GetProperty("failed").GetInt32());

        Assert.Equal("Updated", updated.GetProperty("status").GetString());
        var updatedBody = updated.GetProperty("candidate");
        Assert.False(updatedBody.GetProperty("created").GetBoolean());
        Assert.Equal("Danielle", updatedBody.GetProperty("firstName").GetString());
        Assert.Equal(body.GetProperty("candidateId").GetGuid(), updatedBody.GetProperty("candidateId").GetGuid());
    }

    [Fact]
    public async Task Batch_SeveralCandidates_ReturnsOneResultPerItemInOrder()
    {
        var (token, _, _) = NewClient("cand-many");

        var response = await Send(HttpMethod.Post, BatchRoute, token, new
        {
            items = new[]
            {
                new { externalId = "c-1", firstName = "A", lastName = "One", email = UniqueEmail() },
                new { externalId = "c-1", firstName = "A", lastName = "Dup", email = UniqueEmail() },
                new { externalId = "c-3", firstName = "C", lastName = "Three", email = UniqueEmail() },
            },
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        var items = json.GetProperty("items");
        Assert.Equal(3, items.GetArrayLength());
        Assert.Equal("Created", items[0].GetProperty("status").GetString());
        AssertFailed(items[1], "duplicate_in_batch", 422);
        Assert.Equal("Created", items[2].GetProperty("status").GetString());
        Assert.Equal(2, json.GetProperty("succeeded").GetInt32());
        Assert.Equal(1, json.GetProperty("failed").GetInt32());
    }

    [Fact]
    public async Task Batch_NewCandidate_GetsTheClientsSourceLabel()
    {
        var (token, _, _) = NewClient("cand-source");
        var email = UniqueEmail();

        await PutCandidate(token, "c-1", Candidate(email));

        using var tenant = Open();
        Assert.Equal("cand-source", tenant.Candidate.AsNoTracking().Single(x => x.Email == email).Source);
    }

    [Fact]
    public async Task Batch_SecondClientWithTheSameEmail_MatchesTheExistingCandidate()
    {
        var (a, _, _) = NewClient("match-a");
        var (b, _, _) = NewClient("match-b");
        var email = UniqueEmail();

        var first = await PutCandidate(a, "a-1", Candidate(email));
        var second = await PutCandidate(b, "b-77", Candidate(email.ToUpperInvariant()));

        Assert.Equal("Created", second.GetProperty("status").GetString());
        var body = second.GetProperty("candidate");
        Assert.True(body.GetProperty("matchedExisting").GetBoolean());
        Assert.Equal(first.GetProperty("candidate").GetProperty("candidateId").GetGuid(), body.GetProperty("candidateId").GetGuid());
    }

    [Fact]
    public async Task Batch_StaleSourceUpdatedAt_IsIgnoredWithAppliedFalse_Inside200()
    {
        var (token, _, _) = NewClient("cand-stale");
        var email = UniqueEmail();
        var t = new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);
        await PutCandidate(token, "c-1", Candidate(email, first: "Newer", sourceUpdatedAt: t));

        var stale = await PutCandidate(token, "c-1", Candidate(email, first: "Older", sourceUpdatedAt: t.AddHours(-1)));

        Assert.Equal("Ignored", stale.GetProperty("status").GetString());
        var body = stale.GetProperty("candidate");
        Assert.False(body.GetProperty("applied").GetBoolean());
        Assert.Equal("Newer", body.GetProperty("firstName").GetString());
    }

    [Fact]
    public async Task Batch_EmailOfAnotherCandidate_FailsThatItemWith409Code_AndChangesNothing()
    {
        var (token, _, _) = NewClient("cand-conflict");
        var mine = UniqueEmail();
        var taken = UniqueEmail();
        await PutCandidate(token, "c-1", Candidate(mine));
        await PutCandidate(token, "c-2", Candidate(taken, first: "Other"));

        var item = await PutCandidate(token, "c-1", Candidate(taken, first: "Renamed"));

        AssertFailed(item, "email_belongs_to_another_candidate", 409);
        var current = await Json(await Send(HttpMethod.Get, "api/v1/candidates/c-1", token));
        Assert.Equal("Dana", current.GetProperty("firstName").GetString());
        Assert.Equal(mine, current.GetProperty("email").GetString());
    }

    [Theory]
    [InlineData("""{"externalId":"c-1","firstName":"","lastName":"R","email":"a@b.io"}""")]
    [InlineData("""{"externalId":"c-1","firstName":"D","lastName":"R"}""")]
    [InlineData("""{"externalId":"c-1","firstName":"D","lastName":"R","email":"nope"}""")]
    [InlineData("""{"externalId":"c-1","lastName":"R","email":"a@b.io"}""")]
    [InlineData("""{"firstName":"D","lastName":"R","email":"a@b.io"}""")]
    [InlineData("""{"externalId":"bad id","firstName":"D","lastName":"R","email":"a@b.io"}""")]
    public async Task Batch_InvalidItem_FailsWith422ValidationFailed_InsideA200(string itemJson)
    {
        var (token, _, _) = NewClient("cand-invalid-" + Guid.NewGuid().ToString("N")[..8]);

        var response = await Send(HttpMethod.Post, BatchRoute, token, "{\"items\":[" + itemJson + "]}");

        AssertFailed(await OnlyItem(response), "validation_failed", 422);
    }

    [Fact]
    public async Task Batch_EmptyOrOversizedList_Returns422WithValidationFailedCode()
    {
        var (token, _, _) = NewClient("cand-envelope");

        var empty = await Send(HttpMethod.Post, BatchRoute, token, new { items = Array.Empty<object>() });
        var missing = await Send(HttpMethod.Post, BatchRoute, token, "{}");
        var tooMany = await Send(HttpMethod.Post, BatchRoute, token, new
        {
            items = Enumerable.Range(0, 251).Select(i => new { externalId = $"x-{i}", firstName = "A", lastName = "B", email = $"x{i}@example.com" }).ToArray(),
        });

        foreach (var response in new[] { empty, missing, tooMany })
        {
            Assert.Equal((HttpStatusCode)422, response.StatusCode);
            Assert.Equal("validation_failed", (await Json(response)).GetProperty("code").GetString());
        }
    }

    [Fact]
    public async Task Batch_ReplayedTwice_IsIdempotent()
    {
        var (token, _, _) = NewClient("cand-replay");
        var email = UniqueEmail();

        var first = (await PutCandidate(token, "c-1", Candidate(email))).GetProperty("candidate");
        var replay = (await PutCandidate(token, "c-1", Candidate(email))).GetProperty("candidate");

        Assert.Equal(first.GetProperty("candidateId").GetGuid(), replay.GetProperty("candidateId").GetGuid());
        Assert.Equal(first.GetProperty("updatedAt").GetDateTime(), replay.GetProperty("updatedAt").GetDateTime());
        using var tenant = Open();
        Assert.Equal(1, tenant.Candidate.Count(x => x.Email == email));
    }

    [Fact]
    public async Task TheSingleCandidateWriteRoutesNoLongerExist()
    {
        var (token, _, _) = NewClient("cand-no-single");
        await PutCandidate(token, "c-1", Candidate(UniqueEmail()));

        var put = await Send(HttpMethod.Put, "api/v1/candidates/c-1", token, Candidate(UniqueEmail()));
        var delete = await Send(HttpMethod.Delete, "api/v1/candidates/c-1", token);
        var resume = await Send(HttpMethod.Put, "api/v1/candidates/c-1/resume", token, "{}");

        Assert.Contains(put.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
        Assert.Contains(delete.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
        Assert.Contains(resume.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
    }

    // ---------- get / never exposed ----------

    [Fact]
    public async Task Get_ReturnsOnlyTheProfileFieldsThisClientSent_NothingRecruiterInternal()
    {
        var (a, _, _) = NewClient("get-a");
        var (b, _, _) = NewClient("get-b");
        var email = UniqueEmail();
        await PutCandidate(a, "a-1", Candidate(email, first: "FromA", phone: "+1-A"));
        await PutCandidate(b, "b-1", Candidate(email, first: "FromB", phone: "+1-B"));

        var seenByA = await Json(await Send(HttpMethod.Get, "api/v1/candidates/a-1", a));

        Assert.Equal("FromA", seenByA.GetProperty("firstName").GetString());
        Assert.Equal("+1-A", seenByA.GetProperty("phone").GetString());
        var names = seenByA.EnumerateObject().Select(p => p.Name).ToHashSet();
        foreach (var forbidden in new[] { "tags", "notes", "source", "referredByUserId", "identityVerificationStatus", "resumeUrl", "integrationClientId" })
            Assert.DoesNotContain(forbidden, names);
    }

    [Fact]
    public async Task Get_AnotherClientsExternalId_IsIdenticalToAnUnknownOne()
    {
        var (a, _, _) = NewClient("iso-a");
        var (b, _, _) = NewClient("iso-b");
        await PutCandidate(a, "private-1", Candidate(UniqueEmail()));

        var foreign = await Send(HttpMethod.Get, "api/v1/candidates/private-1", b);
        var unknown = await Send(HttpMethod.Get, "api/v1/candidates/never-existed", b);

        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        var foreignBody = await Json(foreign);
        var unknownBody = await Json(unknown);
        Assert.Equal("candidate_not_found", foreignBody.GetProperty("code").GetString());
        Assert.Equal(unknownBody.GetProperty("code").GetString(), foreignBody.GetProperty("code").GetString());
        Assert.Equal(unknownBody.GetProperty("detail").GetString(), foreignBody.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task EveryCandidateRoute_UsedByAnotherClient_IsCandidateNotFound_AndTouchesNothing()
    {
        var (a, _, _) = NewClient("all-a");
        var (b, _, _) = NewClient("all-b");
        await PutCandidate(a, "a-1", Candidate(UniqueEmail()));

        var resume = await UploadResume(b, "a-1", [1, 2, 3]);
        var unlink = await UnlinkOne(b, "a-1");
        var get = await Send(HttpMethod.Get, "api/v1/candidates/a-1", b);

        AssertFailed(resume, "candidate_not_found", 404);
        AssertFailed(unlink, "candidate_not_found", 404);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.False((await Json(await Send(HttpMethod.Get, "api/v1/candidates/a-1", a))).GetProperty("hasResume").GetBoolean());
    }

    // ---------- resumes ----------

    [Fact]
    public async Task Resumes_Pdf_IsStoredAndShownAsHasResume()
    {
        var (token, _, _) = NewClient("resume-ok");
        var email = UniqueEmail();
        await PutCandidate(token, "c-1", Candidate(email));

        var item = await UploadResume(token, "c-1", Encoding.ASCII.GetBytes("%PDF-1.4 test"), "Dana Reyes CV.pdf");

        Assert.Equal("Updated", item.GetProperty("status").GetString());
        var body = item.GetProperty("candidate");
        Assert.True(body.GetProperty("hasResume").GetBoolean());
        Assert.Equal("Dana Reyes CV.pdf", body.GetProperty("resumeFileName").GetString());
        using var tenant = Open();
        var row = tenant.Candidate.AsNoTracking().Single(x => x.Email == email);
        Assert.Equal("Dana Reyes CV.pdf", row.ResumeFileName);
        Assert.Matches("^[0-9a-f]{32}$", row.ResumeUrl!);   // an opaque server-generated key, never the client's file name
        Assert.True((await Json(await Send(HttpMethod.Get, "api/v1/candidates/c-1", token))).GetProperty("hasResume").GetBoolean());
    }

    [Fact]
    public async Task Resumes_SeveralFiles_ArePairedWithTheirExternalIdsByPosition_AndFailuresStayPerItem()
    {
        var (token, _, _) = NewClient("resume-many");
        await PutCandidate(token, "c-1", Candidate(UniqueEmail()));
        await PutCandidate(token, "c-2", Candidate(UniqueEmail()));

        var response = await UploadResumes(token, ["c-1", "nobody", "c-2"],
        [
            ([1, 2, 3], "one.pdf", "application/pdf"),
            ([1, 2, 3], "two.pdf", "application/pdf"),
            ([1, 2, 3], "three.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
        ]);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await Json(response);
        var items = json.GetProperty("items");
        Assert.Equal(new[] { "c-1", "nobody", "c-2" }, items.EnumerateArray().Select(x => x.GetProperty("externalId").GetString()));
        Assert.Equal("one.pdf", items[0].GetProperty("candidate").GetProperty("resumeFileName").GetString());
        AssertFailed(items[1], "candidate_not_found", 404);
        Assert.Equal("three.docx", items[2].GetProperty("candidate").GetProperty("resumeFileName").GetString());
        Assert.Equal(2, json.GetProperty("succeeded").GetInt32());
        Assert.Equal(1, json.GetProperty("failed").GetInt32());
    }

    [Theory]
    [InlineData("resume.exe", "application/pdf")]
    [InlineData("resume.pdf", "text/plain")]
    [InlineData("resume.pdf", "application/msword")]
    [InlineData("resume", "application/pdf")]
    public async Task Resumes_WrongTypeOrMismatch_FailsThatItemWith422(string fileName, string contentType)
    {
        var (token, _, _) = NewClient("resume-type-" + Guid.NewGuid().ToString("N")[..8]);
        await PutCandidate(token, "c-1", Candidate(UniqueEmail()));

        var item = await UploadResume(token, "c-1", [1, 2, 3], fileName, contentType);

        AssertFailed(item, "validation_failed", 422);
    }

    [Fact]
    public async Task Resumes_EmptyFile_FailsThatItemWith422()
    {
        var (token, _, _) = NewClient("resume-empty");
        await PutCandidate(token, "c-1", Candidate(UniqueEmail()));

        AssertFailed(await UploadResume(token, "c-1", []), "validation_failed", 422);
    }

    [Fact]
    public async Task Resumes_MissingFilesPart_Returns422()
    {
        var (token, _, _) = NewClient("resume-nopart");
        await PutCandidate(token, "c-1", Candidate(UniqueEmail()));

        var response = await UploadResumes(token, ["c-1"], [([1, 2, 3], "resume.pdf", "application/pdf")], filesPartName: "attachment");

        Assert.Equal((HttpStatusCode)422, response.StatusCode);
    }

    [Fact]
    public async Task Resumes_CountsThatDoNotMatch_Or_MoreThanTwentyFiles_Return422()
    {
        var (token, _, _) = NewClient("resume-counts");
        (byte[] Bytes, string FileName, string ContentType) pdf = (new byte[] { 1, 2, 3 }, "resume.pdf", "application/pdf");

        var mismatch = await UploadResumes(token, ["c-1", "c-2"], [pdf]);
        var tooMany = await UploadResumes(token, Enumerable.Range(0, 21).Select(i => $"c-{i}").ToArray(), Enumerable.Repeat(pdf, 21).ToArray());

        Assert.Equal((HttpStatusCode)422, mismatch.StatusCode);
        Assert.Equal("validation_failed", (await Json(mismatch)).GetProperty("code").GetString());
        Assert.Equal((HttpStatusCode)422, tooMany.StatusCode);
    }

    [Fact]
    public async Task Resumes_FileOverTenMegabytes_FailsOnlyItsItemWith413_AndTheOthersApply()
    {
        var (token, _, _) = NewClient("resume-big");
        await PutCandidate(token, "c-1", Candidate(UniqueEmail()));
        await PutCandidate(token, "c-2", Candidate(UniqueEmail()));

        var response = await UploadResumes(token, ["c-1", "c-2"],
        [
            (new byte[10 * 1024 * 1024 + 1], "big.pdf", "application/pdf"),
            ([1, 2, 3], "small.pdf", "application/pdf"),
        ]);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = (await Json(response)).GetProperty("items");
        AssertFailed(items[0], "payload_too_large", 413);
        Assert.Equal("Updated", items[1].GetProperty("status").GetString());
        Assert.False((await Json(await Send(HttpMethod.Get, "api/v1/candidates/c-1", token))).GetProperty("hasResume").GetBoolean());
        Assert.True((await Json(await Send(HttpMethod.Get, "api/v1/candidates/c-2", token))).GetProperty("hasResume").GetBoolean());
    }

    [Fact]
    public async Task Resumes_ExactlyTenMegabytes_IsAccepted()
    {
        var (token, _, _) = NewClient("resume-max");
        await PutCandidate(token, "c-1", Candidate(UniqueEmail()));

        var item = await UploadResume(token, "c-1", new byte[10 * 1024 * 1024]);

        Assert.Equal("Updated", item.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Resumes_SentAsJson_Returns415_AndAResumeUrlIsNeverFetched()
    {
        var (token, _, _) = NewClient("resume-json");
        await PutCandidate(token, "c-1", Candidate(UniqueEmail()));

        var response = await Send(HttpMethod.Post, ResumesRoute, token, new { externalIds = new[] { "c-1" }, resumeUrl = "http://169.254.169.254/latest/meta-data/" });

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task Resumes_ForAnUnknownCandidate_FailsThatItemWith404()
    {
        var (token, _, _) = NewClient("resume-unknown");

        var item = await UploadResume(token, "nobody", [1, 2, 3]);

        AssertFailed(item, "candidate_not_found", 404);
    }

    // ---------- unlink ----------

    [Fact]
    public async Task Unlink_ReturnsUpdatedWithoutACandidate_UnlinksTheClient_AndKeepsTheHireHubCandidate()
    {
        var (a, _, _) = NewClient("del-a");
        var (b, _, _) = NewClient("del-b");
        var email = UniqueEmail();
        await PutCandidate(a, "a-1", Candidate(email));
        await PutCandidate(b, "b-1", Candidate(email));

        var unlinked = await UnlinkOne(a, "a-1");

        Assert.Equal("Updated", unlinked.GetProperty("status").GetString());
        Assert.False(unlinked.TryGetProperty("candidate", out var candidate) && candidate.ValueKind != JsonValueKind.Null);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(HttpMethod.Get, "api/v1/candidates/a-1", a)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(HttpMethod.Get, "api/v1/candidates/b-1", b)).StatusCode);
        AssertFailed(await UnlinkOne(a, "a-1"), "candidate_not_found", 404);
        using var tenant = Open();
        Assert.Equal(1, tenant.Candidate.Count(x => x.Email == email));
    }

    [Fact]
    public async Task Unlink_EmptyList_Returns422_AndMixedItemsAreIndependent()
    {
        var (token, _, _) = NewClient("unlink-mixed");
        await PutCandidate(token, "c-1", Candidate(UniqueEmail()));

        var empty = await Send(HttpMethod.Post, UnlinkRoute, token, new { items = Array.Empty<object>() });
        var mixed = await Send(HttpMethod.Post, UnlinkRoute, token, new { items = new[] { new { externalId = "c-1" }, new { externalId = "nope" } } });

        Assert.Equal((HttpStatusCode)422, empty.StatusCode);
        var json = await Json(mixed);
        Assert.Equal("Updated", json.GetProperty("items")[0].GetProperty("status").GetString());
        AssertFailed(json.GetProperty("items")[1], "candidate_not_found", 404);
        Assert.Equal(1, json.GetProperty("succeeded").GetInt32());
        Assert.Equal(1, json.GetProperty("failed").GetInt32());
    }

    // ---------- auth ----------

    [Fact]
    public async Task NoToken_Returns401_OnEveryCandidateRoute()
    {
        foreach (var (method, url) in new[]
                 {
                     (HttpMethod.Post, BatchRoute), (HttpMethod.Get, "api/v1/candidates/c-1"),
                     (HttpMethod.Post, UnlinkRoute), (HttpMethod.Post, ResumesRoute),
                 })
        {
            var response = await _client.SendAsync(new HttpRequestMessage(method, url));
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task UnboundToken_And_InactiveClient_Get403()
    {
        var unbound = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(unbound, _factory.TenantId, null, "legacy", integrationClientId: null);
        var (inactive, _, _) = NewClient("cand-inactive", active: false);

        var unboundResponse = await PostCandidate(unbound, "c-1", Candidate(UniqueEmail()));
        var inactiveResponse = await Send(HttpMethod.Get, "api/v1/candidates/c-1", inactive);

        Assert.Equal(HttpStatusCode.Forbidden, unboundResponse.StatusCode);
        Assert.Equal("token_not_bound_to_client", (await Json(unboundResponse)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, inactiveResponse.StatusCode);
        Assert.Equal("integration_client_inactive", (await Json(inactiveResponse)).GetProperty("code").GetString());
    }

    // ---------- audit ----------

    [Fact]
    public async Task Writes_AreAuditedWithTheTokenAndTheClientAsActor()
    {
        var (token, tokenId, clientId) = NewClient("audit-actor");
        var email = UniqueEmail();

        var created = await PutCandidate(token, "c-1", Candidate(email));
        var candidateId = created.GetProperty("candidate").GetProperty("candidateId").GetGuid();
        await UploadResume(token, "c-1", [1, 2, 3]);
        await UnlinkOne(token, "c-1");

        using var tenant = Open();
        var entries = tenant.AuditEntry.AsNoTracking().Where(x => x.ActorIntegrationClientId == clientId).ToList();
        Assert.Contains(entries, e => e.SubjectType == AuditSubjectTypeConstants.Candidate && e.SubjectId == candidateId && e.Action == AuditActionConstants.Create);
        Assert.Contains(entries, e => e.SubjectType == AuditSubjectTypeConstants.Candidate && e.SubjectId == candidateId && e.Action == AuditActionConstants.Update);
        Assert.Contains(entries, e => e.SubjectType == AuditSubjectTypeConstants.ExternalReference && e.Action == AuditActionConstants.Delete);
        Assert.All(entries, e =>
        {
            Assert.Equal(tokenId, e.ActorApiTokenId);
            Assert.Null(e.ActorUserId);
            Assert.True(AuditEntryHasher.Verifies(e));
        });
    }

    // ---------- documentation ----------

    [Fact]
    public async Task Swagger_DocumentsTheBatchCandidateRoutes_AndNoSingleCandidateWrite()
    {
        var response = await _client.GetAsync("swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var paths = (await Json(response)).GetProperty("paths");
        var candidate = paths.GetProperty("/api/v1/candidates/{externalId}");
        Assert.True(candidate.TryGetProperty("get", out _));
        Assert.False(candidate.TryGetProperty("put", out _));
        Assert.False(candidate.TryGetProperty("delete", out _));
        Assert.False(paths.TryGetProperty("/api/v1/candidates/{externalId}/resume", out _));
        Assert.True(paths.GetProperty("/api/v1/candidates:batch").TryGetProperty("post", out _));
        Assert.True(paths.GetProperty("/api/v1/candidates:unlink").TryGetProperty("post", out _));
        var resumes = paths.GetProperty("/api/v1/candidates:resumes").GetProperty("post");
        Assert.True(resumes.GetProperty("requestBody").GetProperty("content").TryGetProperty("multipart/form-data", out _));
    }
}
