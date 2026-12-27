using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Nullref.HireHub.IntegrationApi.Limits;

namespace Nullref.HireHub.IntegrationApi.Tests;

/// <summary>Chunk 46f: X-Correlation-Id, the per-client rate limits, the failed-authentication limiter and the body limits, against the
/// real pipeline (TestServer). Kestrel's own body limit is <see cref="KestrelBodyLimitTests"/>. Writes are batch-only: the body limits are 1 MB for JSON, 8 MB on
/// the <c>:batch</c> routes and <see cref="IntegrationLimitsOptions.MaxBatchResumeBodyBytes"/> on <c>POST /candidates:resumes</c>.</summary>
/// <summary>The multipart body of <c>POST /candidates:resumes</c>: the repeated <c>externalIds</c> fields and the repeated <c>files</c> parts, paired by position.</summary>
internal static class ResumeForms
{
    public static MultipartFormDataContent Create(params (string ExternalId, int Bytes)[] resumes)
    {
        var form = new MultipartFormDataContent();
        foreach (var (externalId, bytes) in resumes)
        {
            form.Add(new StringContent(externalId), "externalIds");
            var file = new ByteArrayContent(new byte[bytes]);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(file, "files", "resume.pdf");
        }

        return form;
    }

    /// <summary>A JSON body of exactly <paramref name="totalBytes"/> for the action routes (<c>{ "items": [ { "externalId": ... } ] }</c>), padded inside the external id.</summary>
    public static string ActionJsonOfSize(int totalBytes)
    {
        const string prefix = "{\"items\":[{\"externalId\":\"";
        const string suffix = "\"}]}";
        return prefix + new string('1', totalBytes - prefix.Length - suffix.Length) + suffix;
    }
}

/// <summary>The real host with a small <see cref="IntegrationLimitsOptions.MaxBatchResumeBodyBytes"/> (15 MB: one 10 MB resume fits, two do not), so the resume batch limit can be reached without sending 200 MB.</summary>
public class SmallResumeBatchFactory : IntegrationApiFactory
{
    public const long MaxBatchResumeBodyBytes = 15 * 1024 * 1024;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
            [new KeyValuePair<string, string?>("IntegrationLimits:MaxBatchResumeBodyBytes", MaxBatchResumeBodyBytes.ToString(System.Globalization.CultureInfo.InvariantCulture))]));
    }
}

/// <summary><see cref="SmallResumeBatchFactory"/> on a real loopback Kestrel server (for the chunked body that has no Content-Length).</summary>
public class SmallResumeBatchKestrelFactory : SmallResumeBatchFactory
{
    public SmallResumeBatchKestrelFactory()
    {
        UseKestrel(0);
    }
}

public class CorrelationIdTests : IClassFixture<IntegrationApiFactory>
{
    private readonly IntegrationApiFactory _factory;
    private readonly HttpClient _client;

    public CorrelationIdTests(IntegrationApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private string NewToken()
    {
        var token = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(token, _factory.TenantId, null, integrationClientId: _factory.DefaultClientId);
        return token;
    }

    private static HttpRequestMessage Get(string url, string? token = null, string? correlationId = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (token != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (correlationId != null)
            request.Headers.TryAddWithoutValidation("X-Correlation-Id", correlationId);
        return request;
    }

    private static string CorrelationOf(HttpResponseMessage response) => Assert.Single(response.Headers.GetValues("X-Correlation-Id"));

    [Fact]
    public async Task ASuppliedId_IsEchoed()
    {
        var response = await _client.SendAsync(Get("api/v1/ping", NewToken(), "order-sync:4821.a_b-c"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("order-sync:4821.a_b-c", CorrelationOf(response));
    }

    [Fact]
    public async Task WithoutOne_AFreshIdIsGenerated_EachTime()
    {
        var first = CorrelationOf(await _client.SendAsync(Get("api/v1/ping", NewToken())));
        var second = CorrelationOf(await _client.SendAsync(Get("api/v1/ping", NewToken())));

        Assert.Matches("^[0-9a-f]{32}$", first);
        Assert.NotEqual(first, second);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("semi;colon")]
    [InlineData("<script>")]
    public async Task AnUnsafeSuppliedId_IsReplacedNotEchoed(string unsafeValue)
    {
        var id = CorrelationOf(await _client.SendAsync(Get("api/v1/ping", NewToken(), unsafeValue)));

        Assert.NotEqual(unsafeValue, id);
        Assert.Matches("^[0-9a-f]{32}$", id);
    }

    [Fact]
    public async Task AnOverlongSuppliedId_IsReplaced()
    {
        var id = CorrelationOf(await _client.SendAsync(Get("api/v1/ping", NewToken(), new string('a', 101))));
        Assert.Equal(32, id.Length);

        var maxId = new string('b', 100);
        Assert.Equal(maxId, CorrelationOf(await _client.SendAsync(Get("api/v1/ping", NewToken(), maxId))));
    }

    [Fact]
    public async Task ItIsOnEveryKindOfResponse_401_404_Health_AndSwagger()
    {
        foreach (var (url, token, expected) in new (string, string?, HttpStatusCode)[]
        {
            ("api/v1/ping", null, HttpStatusCode.Unauthorized),
            ("api/v1/ping", "hh_notatoken", HttpStatusCode.Unauthorized),
            ("api/v1/jobs/unknown-job", NewToken(), HttpStatusCode.NotFound),
            ("health", null, HttpStatusCode.OK),
            ("swagger/v1/swagger.json", null, HttpStatusCode.OK),
        })
        {
            var response = await _client.SendAsync(Get(url, token, "abc-123"));
            Assert.Equal(expected, response.StatusCode);
            Assert.Equal("abc-123", CorrelationOf(response));
        }
    }

    [Fact]
    public async Task ItIsOnAnUnhandledErrorResponseToo()
    {
        // The probe controller throws a plain exception; the exception handler middleware clears the response, so the header
        // must be set in OnStarting rather than up front.
        var response = await _client.SendAsync(Get("api/v1/probe/boom", NewToken(), "boom-1"));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("boom-1", CorrelationOf(response));
    }
}

public class RateLimitTests : IClassFixture<SmallLimitsFactory>
{
    private readonly SmallLimitsFactory _factory;
    private readonly HttpClient _client;

    public RateLimitTests(SmallLimitsFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private (string Token, Guid ClientId) NewClient(string slug, bool active = true)
    {
        var clientId = _factory.SeedClient(slug, slug, isActive: active);
        var token = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(token, _factory.TenantId, null, "t", clientId);
        return (token, clientId);
    }

    private Task<HttpResponseMessage> Ping(string token, string? correlationId = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/ping");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (correlationId != null)
            request.Headers.TryAddWithoutValidation("X-Correlation-Id", correlationId);
        return _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> Upload(string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/candidates:resumes");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = ResumeForms.Create(("nobody", 3));
        return _client.SendAsync(request);
    }

    [Fact]
    public async Task AClient_GetsItsBurst_ThenA429_WithRetryAfterAndTheStableCode()
    {
        var (token, _) = NewClient("rl-burst");

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await Ping(token)).StatusCode);

        var limited = await Ping(token, "corr-429");

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("corr-429", Assert.Single(limited.Headers.GetValues("X-Correlation-Id")));
        var retryAfter = int.Parse(Assert.Single(limited.Headers.GetValues("Retry-After")));
        Assert.InRange(retryAfter, 1, 60);
        using var body = JsonDocument.Parse(await limited.Content.ReadAsStringAsync());
        Assert.Equal("rate_limit_exceeded", body.RootElement.GetProperty("code").GetString());
        Assert.Equal(429, body.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("Too Many Requests", body.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task TheLimitIsPerClient_AnotherClientIsUnaffected_AndTwoTokensOfOneClientShareIt()
    {
        var (tokenA, clientA) = NewClient("rl-a");
        var (tokenB, _) = NewClient("rl-b");
        var secondTokenOfA = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(secondTokenOfA, _factory.TenantId, null, "rotated", clientA);

        Assert.Equal(HttpStatusCode.OK, (await Ping(tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Ping(secondTokenOfA)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Ping(tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Ping(secondTokenOfA)).StatusCode);   // rotation does not double the allowance
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Ping(tokenA)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Ping(tokenB)).StatusCode);
    }

    [Fact]
    public async Task HealthAndSwagger_AreNeverRateLimited()
    {
        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("health")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("swagger/v1/swagger.json")).StatusCode);
        }
    }

    [Fact]
    public async Task ResumeUploads_HaveTheirOwnLimit_AndDoNotSpendTheGeneralBucket()
    {
        var (token, _) = NewClient("rl-upload");

        Assert.Equal(HttpStatusCode.OK, (await Upload(token)).StatusCode);   // the batch answers 200 (its one item fails: the candidate does not exist): the request got past the limiter
        Assert.Equal(HttpStatusCode.OK, (await Upload(token)).StatusCode);
        var limited = await Upload(token);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotEmpty(limited.Headers.GetValues("Retry-After"));
        using var body = JsonDocument.Parse(await limited.Content.ReadAsStringAsync());
        Assert.Equal("rate_limit_exceeded", body.RootElement.GetProperty("code").GetString());

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await Ping(token)).StatusCode);   // the general burst of 3 is untouched
    }

    [Fact]
    public async Task ABlockedOrInactiveClient_IsRefusedBeforeItSpendsAnything()
    {
        var (token, _) = NewClient("rl-inactive", active: false);

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Forbidden, (await Ping(token)).StatusCode);   // always 403, never 429
    }

    [Fact]
    public async Task AnUnboundLegacyToken_IsLimitedPerToken()
    {
        var legacy = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(legacy, _factory.TenantId, null, "legacy");

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await Ping(legacy)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Ping(legacy)).StatusCode);
    }
}

public class FailedAuthenticationLimiterTests : IClassFixture<SmallLimitsFactory>
{
    private readonly SmallLimitsFactory _factory;
    private readonly HttpClient _client;

    public FailedAuthenticationLimiterTests(SmallLimitsFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private Task<HttpResponseMessage> Ping(string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/ping");
        if (token != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }

    [Fact]
    public async Task OnlyFailuresCount_ThenTheAddressIsRefusedWithoutALookup_UntilTheWindowEnds()
    {
        _factory.Clock.Advance(TimeSpan.FromMinutes(5));   // every test of this class shares one address bucket: start from a fresh window
        var valid = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(valid, _factory.TenantId, null, integrationClientId: _factory.DefaultClientId);

        // Successful requests never count (limit is 3 failures).
        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.OK, (await Ping(valid)).StatusCode);

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await Ping("hh_" + Guid.NewGuid().ToString("N"))).StatusCode);

        var refused = await Ping("hh_" + Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        var retryAfter = int.Parse(Assert.Single(refused.Headers.GetValues("Retry-After")));
        Assert.InRange(retryAfter, 1, 60);
        using (var body = JsonDocument.Parse(await refused.Content.ReadAsStringAsync()))
            Assert.Equal("too_many_failed_authentications", body.RootElement.GetProperty("code").GetString());
        Assert.NotEmpty(refused.Headers.GetValues("X-Correlation-Id"));

        // The whole address is refused for the rest of the window under /api, even with a valid token; /health and Swagger are not.
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Ping(valid)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("swagger/v1/swagger.json")).StatusCode);

        // Refused requests do not extend the window: 30 s later it is still closed, 60 s after the first failure it is open again.
        _factory.Clock.Advance(TimeSpan.FromSeconds(30));
        var still = await Ping(valid);
        Assert.Equal(HttpStatusCode.TooManyRequests, still.StatusCode);
        Assert.InRange(int.Parse(Assert.Single(still.Headers.GetValues("Retry-After"))), 1, 30);

        _factory.Clock.Advance(TimeSpan.FromSeconds(31));
        Assert.Equal(HttpStatusCode.OK, (await Ping(valid)).StatusCode);
    }

    [Fact]
    public async Task ARequestWithNoTokenAtAll_IsAFailureToo()
    {
        _factory.Clock.Advance(TimeSpan.FromMinutes(5));

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await Ping(null)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Ping(null)).StatusCode);
    }
}

public class FailedAuthenticationLimiterUnitTests
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    [Fact]
    public void CountsPerAddress_AndTheWindowRollsOver()
    {
        var clock = new ManualTimeProvider();
        var limiter = new FailedAuthenticationLimiter(clock);

        for (var i = 0; i < 2; i++)
            limiter.RecordFailure("1.1.1.1", Window);
        Assert.False(limiter.IsBlocked("1.1.1.1", 3, Window, out _));

        limiter.RecordFailure("1.1.1.1", Window);
        Assert.True(limiter.IsBlocked("1.1.1.1", 3, Window, out var retry));
        Assert.Equal(Window, retry);
        Assert.False(limiter.IsBlocked("2.2.2.2", 3, Window, out _));

        clock.Advance(Window);
        Assert.False(limiter.IsBlocked("1.1.1.1", 3, Window, out _));
        limiter.RecordFailure("1.1.1.1", Window);   // a new window starts at 1
        Assert.False(limiter.IsBlocked("1.1.1.1", 3, Window, out _));
    }

    [Fact]
    public void ExpiredAddressesAreSweptOut_SoMemoryStaysBounded()
    {
        var clock = new ManualTimeProvider();
        var limiter = new FailedAuthenticationLimiter(clock);

        for (var i = 0; i < 500; i++)
            limiter.RecordFailure($"10.0.{i / 250}.{i % 250}", Window);
        Assert.Equal(500, limiter.TrackedAddresses);

        clock.Advance(TimeSpan.FromMinutes(2));
        limiter.RecordFailure("9.9.9.9", Window);

        Assert.Equal(1, limiter.TrackedAddresses);
    }
}

public class BodyLimitTests : IClassFixture<IntegrationApiFactory>
{
    private readonly IntegrationApiFactory _factory;
    private readonly HttpClient _client;

    public BodyLimitTests(IntegrationApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private string NewToken()
    {
        var token = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(token, _factory.TenantId, null, integrationClientId: _factory.DefaultClientId);
        return token;
    }

    // POST /candidates:unlink is a non-batch JSON route, so it has the default 1 MB body limit (like :deactivate, :reactivate, :invite and :withdraw).
    private async Task<HttpResponseMessage> PostUnlink(string json, string? token = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/candidates:unlink")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token ?? NewToken());
        return await _client.SendAsync(request);
    }

    private static async Task AssertPayloadTooLarge(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("payload_too_large", body.RootElement.GetProperty("code").GetString());
        Assert.Equal(413, body.RootElement.GetProperty("status").GetInt32());
        Assert.NotEmpty(response.Headers.GetValues("X-Correlation-Id"));
    }

    [Fact]
    public async Task AJsonBodyOverOneMegabyte_Is413PayloadTooLarge()
        => await AssertPayloadTooLarge(await PostUnlink(ResumeForms.ActionJsonOfSize(1_048_577)));

    [Fact]
    public async Task AJsonBodyOfExactlyOneMegabyte_IsReadNormally()
    {
        // The 1 MB external id fails its own item (or the model), which proves the body was accepted and read: anything but the 413 of the body limit, and no server error.
        var response = await PostUnlink(ResumeForms.ActionJsonOfSize(1_048_576));
        Assert.NotEqual(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.True((int)response.StatusCode < 500, $"{response.StatusCode}");
    }

    [Theory]
    [InlineData("api/v1/users:deactivate")]
    [InlineData("api/v1/users:reactivate")]
    [InlineData("api/v1/users:invite")]
    [InlineData("api/v1/candidates:unlink")]
    [InlineData("api/v1/applications:withdraw")]
    public async Task TheActionBatchRoutes_KeepTheDefaultOneMegabyteBodyLimit(string url)
        => await AssertPayloadTooLarge(await SendJob(HttpMethod.Post, url, ResumeForms.ActionJsonOfSize(1_048_577)));

    private static string JobJsonOfSize(int totalBytes)
    {
        const string prefix = "{\"items\":[{\"externalId\":\"big-1\",\"title\":\"Big\",\"status\":\"Open\",\"description\":\"";
        const string suffix = "\"}]}";
        return prefix + new string('a', totalBytes - prefix.Length - suffix.Length) + suffix;
    }

    private async Task<HttpResponseMessage> SendJob(HttpMethod method, string url, string json)
    {
        var request = new HttpRequestMessage(method, url) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", NewToken());
        return await _client.SendAsync(request);
    }

    [Fact]
    public async Task AJobsBatchBodyOverOneMegabyteButUnderEight_IsAccepted_WhileANonBatchRouteStill413s()
    {
        var batch = await SendJob(HttpMethod.Post, "api/v1/jobs:batch", JobJsonOfSize(1_500_000));
        var single = await SendJob(HttpMethod.Post, "api/v1/candidates:unlink", ResumeForms.ActionJsonOfSize(1_500_000));

        Assert.Equal(HttpStatusCode.OK, batch.StatusCode);
        using var body = JsonDocument.Parse(await batch.Content.ReadAsStringAsync());
        Assert.Equal(1, body.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal("Created", body.RootElement.GetProperty("items")[0].GetProperty("status").GetString());
        await AssertPayloadTooLarge(single);
    }

    [Fact]
    public async Task AJobsBatchBodyOfSevenMegabytes_IsAccepted_AndOneOverEightMegabytes_Is413()
    {
        var accepted = await SendJob(HttpMethod.Post, "api/v1/jobs:batch", JobJsonOfSize(7 * 1024 * 1024));
        var refused = await SendJob(HttpMethod.Post, "api/v1/jobs:batch", JobJsonOfSize(8 * 1024 * 1024 + 1));

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        await AssertPayloadTooLarge(refused);
    }

    private static string ApplicationJsonOfSize(int totalBytes)
    {
        const string prefix = "{\"items\":[{\"externalId\":\"big-1\",\"candidateExternalId\":\"c-1\",\"jobExternalId\":\"4821\",\"coverLetter\":\"";
        const string suffix = "\"}]}";
        return prefix + new string('a', totalBytes - prefix.Length - suffix.Length) + suffix;
    }

    private static string CandidateBatchJsonOfSize(int totalBytes)
    {
        const string prefix = "{\"items\":[{\"externalId\":\"big-1\",\"firstName\":\"Dana\",\"lastName\":\"Reyes\",\"email\":\"dana@example.com\",\"phone\":\"";
        const string suffix = "\"}]}";
        return prefix + new string('1', totalBytes - prefix.Length - suffix.Length) + suffix;
    }

    [Fact]
    public async Task AnApplicationsBatchBodyOverOneMegabyteButUnderEight_IsAccepted_WhileANonBatchRouteStill413s()
    {
        // The oversized cover letter fails its own ITEM (validation_failed), which proves the body was accepted and read: the batch answers 200.
        var batch = await SendJob(HttpMethod.Post, "api/v1/applications:batch", ApplicationJsonOfSize(1_500_000));
        var single = await SendJob(HttpMethod.Post, "api/v1/applications:withdraw", ResumeForms.ActionJsonOfSize(1_500_000));

        Assert.Equal(HttpStatusCode.OK, batch.StatusCode);
        using var body = JsonDocument.Parse(await batch.Content.ReadAsStringAsync());
        Assert.Equal(1, body.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal("Failed", body.RootElement.GetProperty("items")[0].GetProperty("status").GetString());
        await AssertPayloadTooLarge(single);
    }

    [Fact]
    public async Task AnApplicationsBatchBodyOfSevenMegabytes_IsAccepted_AndOneOverEightMegabytes_Is413()
    {
        var accepted = await SendJob(HttpMethod.Post, "api/v1/applications:batch", ApplicationJsonOfSize(7 * 1024 * 1024));
        var refused = await SendJob(HttpMethod.Post, "api/v1/applications:batch", ApplicationJsonOfSize(8 * 1024 * 1024 + 1));

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        await AssertPayloadTooLarge(refused);
    }

    [Fact]
    public async Task ACandidatesBatchBodyOverOneMegabyteButUnderEight_IsAccepted_WhileTheUnlinkRouteStill413s()
    {
        // The 1.5 MB phone fails its own ITEM (validation_failed), which proves the body was accepted and read: the batch answers 200.
        var batch = await SendJob(HttpMethod.Post, "api/v1/candidates:batch", CandidateBatchJsonOfSize(1_500_000));
        var unlink = await SendJob(HttpMethod.Post, "api/v1/candidates:unlink", ResumeForms.ActionJsonOfSize(1_500_000));

        Assert.Equal(HttpStatusCode.OK, batch.StatusCode);
        using var body = JsonDocument.Parse(await batch.Content.ReadAsStringAsync());
        Assert.Equal(1, body.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal("Failed", body.RootElement.GetProperty("items")[0].GetProperty("status").GetString());
        await AssertPayloadTooLarge(unlink);
    }

    [Fact]
    public async Task ACandidatesBatchBodyOfSevenMegabytes_IsAccepted_AndOneOverEightMegabytes_Is413()
    {
        var accepted = await SendJob(HttpMethod.Post, "api/v1/candidates:batch", CandidateBatchJsonOfSize(7 * 1024 * 1024));
        var refused = await SendJob(HttpMethod.Post, "api/v1/candidates:batch", CandidateBatchJsonOfSize(8 * 1024 * 1024 + 1));

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        await AssertPayloadTooLarge(refused);
    }

    [Fact]
    public async Task AUsersBatchBodyOverOneMegabyte_IsAccepted_ByTheBatchLimit()
    {
        // Users are not enabled for this client, so the service answers (403): what matters is that it is NOT the 413 of the 1 MB single-body limit.
        var response = await SendJob(HttpMethod.Post, "api/v1/users:batch", "{\"items\":[{\"externalId\":\"u-1\",\"email\":\"u@example.com\",\"firstName\":\"A\",\"lastName\":\"" + new string('b', 1_500_000) + "\"}]}");

        Assert.NotEqual(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task ATooLargeBody_IsRefusedBeforeAuthentication_LikeEveryOtherUnauthenticatedRequest()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/candidates:unlink")
        {
            Content = new StringContent(ResumeForms.ActionJsonOfSize(1_048_577), Encoding.UTF8, "application/json"),
        };
        await AssertPayloadTooLarge(await _client.SendAsync(request));
    }

    [Fact]
    public async Task AMultipartBodyOverElevenMegabytes_IsRefusedOnEveryRouteButTheResumeBatch()
    {
        // Only POST /candidates:resumes takes a multipart body of many files; on any other route a multipart body keeps one file's worth (10 MB plus 1 MB of framing).
        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/candidates:unlink") { Content = ResumeForms.Create(("c-1", 12 * 1024 * 1024)) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", NewToken());

        await AssertPayloadTooLarge(await _client.SendAsync(request));
    }

    [Fact]
    public async Task GetRequestsAndRequestsWithoutABody_AreNotAffected()
        => Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("health")).StatusCode);
}

/// <summary>The body limit of <c>POST /candidates:resumes</c>: <see cref="IntegrationLimitsOptions.MaxBatchResumeBodyBytes"/> (here 15 MB), while one file over 10 MB inside it fails its own item.</summary>
public class ResumeBatchBodyLimitTests : IClassFixture<SmallResumeBatchFactory>
{
    private readonly SmallResumeBatchFactory _factory;
    private readonly HttpClient _client;

    public ResumeBatchBodyLimitTests(SmallResumeBatchFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<HttpResponseMessage> Upload(params (string ExternalId, int Bytes)[] resumes)
    {
        var token = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(token, _factory.TenantId, null, integrationClientId: _factory.DefaultClientId);
        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/candidates:resumes") { Content = ResumeForms.Create(resumes) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _client.SendAsync(request);
    }

    [Fact]
    public async Task ABodyOverTheBatchLimit_Is413PayloadTooLarge_ForTheWholeRequest()
    {
        var response = await Upload(("nobody-1", 10 * 1024 * 1024), ("nobody-2", 10 * 1024 * 1024));   // 20 MB of files against a 15 MB limit

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("payload_too_large", body.RootElement.GetProperty("code").GetString());
        Assert.NotEmpty(response.Headers.GetValues("X-Correlation-Id"));
    }

    [Fact]
    public async Task ATenMegabyteResume_GetsPastTheBodyLimit_AndIsAnsweredPerItem()
    {
        var response = await Upload(("nobody", 10 * 1024 * 1024));

        // 200 with one failed item (the candidate does not exist): the body was read in full and the service was reached.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = Assert.Single(body.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("Failed", item.GetProperty("status").GetString());
        Assert.Equal("candidate_not_found", item.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task AFileOverTenMegabytes_FailsItsOwnItemWith413_AndTheOtherFilesStillGoThrough()
    {
        // The body (10 MB + 1 byte and 3 bytes of files) fits the batch limit, so the 413 is the ITEM's: payload_too_large, status 413, not the response's.
        var response = await Upload(("nobody-big", 10 * 1024 * 1024 + 1), ("nobody-small", 3));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var items = body.RootElement.GetProperty("items");
        Assert.Equal(2, items.GetArrayLength());
        Assert.Equal("nobody-big", items[0].GetProperty("externalId").GetString());
        Assert.Equal("Failed", items[0].GetProperty("status").GetString());
        Assert.Equal("payload_too_large", items[0].GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(413, items[0].GetProperty("error").GetProperty("status").GetInt32());
        Assert.Equal("candidate_not_found", items[1].GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(2, body.RootElement.GetProperty("failed").GetInt32());
    }
}

/// <summary>Kestrel's OWN request-body limit, which TestServer cannot show (earlier chunks could not verify it): the same host on a real
/// loopback Kestrel server. A chunked body has no Content-Length, so only Kestrel's per-request MaxRequestBodySize (set by the middleware)
/// and the exception handler's mapping can produce the 413 body.</summary>
public class KestrelBodyLimitTests : IClassFixture<KestrelIntegrationApiFactory>
{
    private readonly KestrelIntegrationApiFactory _factory;
    private readonly HttpClient _client;

    public KestrelBodyLimitTests(KestrelIntegrationApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private string NewToken()
    {
        var token = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(token, _factory.TenantId, null, integrationClientId: _factory.DefaultClientId);
        return token;
    }

    /// <summary>A body streamed in pieces with no declared length (Transfer-Encoding: chunked).</summary>
    internal sealed class ChunkedContent(long totalBytes, string contentType, byte[]? prefix = null) : HttpContent
    {
        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context)
        {
            var written = 0L;
            if (prefix != null)
            {
                await stream.WriteAsync(prefix);
                written = prefix.Length;
            }

            var block = new byte[64 * 1024];
            Array.Fill(block, (byte)'1');
            while (written < totalBytes)
            {
                var n = (int)Math.Min(block.Length, totalBytes - written);
                await stream.WriteAsync(block.AsMemory(0, n));
                written += n;
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    internal static async Task AssertPayloadTooLarge(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.RequestEntityTooLarge, text);
        using var body = JsonDocument.Parse(text);
        Assert.Equal("payload_too_large", body.RootElement.GetProperty("code").GetString());
        Assert.NotEmpty(response.Headers.GetValues("X-Correlation-Id"));
        Assert.False(response.Headers.Contains("Server"), "Kestrel's Server header is off");
    }

    [Fact]
    public async Task TheHostReallyRunsOnKestrel()
    {
        Assert.NotNull(_client.BaseAddress);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("health")).StatusCode);
    }

    [Fact]
    public async Task AChunkedJobsBatchBodyOverEightMegabytes_Is413WithTheSpecBody_FromKestrelsOwnLimit()
    {
        var prefix = Encoding.UTF8.GetBytes("{\"items\":[{\"externalId\":\"big-1\",\"title\":\"Big\",\"status\":\"Open\",\"description\":\"");
        var content = new ChunkedContent(9 * 1024 * 1024, "application/json", prefix);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/jobs:batch") { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", NewToken());
        request.Headers.TransferEncodingChunked = true;

        await AssertPayloadTooLarge(await _client.SendAsync(request));
    }

    [Fact]
    public async Task AChunkedApplicationsBatchBodyOverEightMegabytes_Is413WithTheSpecBody_FromKestrelsOwnLimit()
    {
        var prefix = Encoding.UTF8.GetBytes("{\"items\":[{\"externalId\":\"big-1\",\"candidateExternalId\":\"c-1\",\"jobExternalId\":\"4821\",\"coverLetter\":\"");
        var content = new ChunkedContent(9 * 1024 * 1024, "application/json", prefix);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/applications:batch") { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", NewToken());
        request.Headers.TransferEncodingChunked = true;

        await AssertPayloadTooLarge(await _client.SendAsync(request));
    }

    [Fact]
    public async Task ADeclaredLengthOverOneMegabyte_Is413WithTheSpecBody()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/candidates:unlink")
        {
            Content = new StringContent(new string('1', 1_048_577), Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", NewToken());

        await AssertPayloadTooLarge(await _client.SendAsync(request));
    }

    [Fact]
    public async Task AChunkedJsonBodyOverOneMegabyte_Is413WithTheSpecBody_FromKestrelsOwnLimit()
    {
        var prefix = Encoding.UTF8.GetBytes("{\"items\":[{\"externalId\":\"");
        var content = new ChunkedContent(2 * 1024 * 1024, "application/json", prefix);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/candidates:unlink") { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", NewToken());
        request.Headers.TransferEncodingChunked = true;

        var response = await _client.SendAsync(request);

        await AssertPayloadTooLarge(response);
    }

    [Fact]
    public async Task ARealTenMegabyteResumeBatch_PassesKestrelsLimit()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/candidates:resumes") { Content = ResumeForms.Create(("nobody", 10 * 1024 * 1024)) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", NewToken());

        // 200 with one failed item (candidate_not_found): the body was read in full by the real server and the service was reached.
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task ANormalRequest_WorksOverRealHttp_AndCarriesTheCorrelationId()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/ping");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", NewToken());
        request.Headers.TryAddWithoutValidation("X-Correlation-Id", "kestrel-1");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("kestrel-1", Assert.Single(response.Headers.GetValues("X-Correlation-Id")));
    }
}

/// <summary>Kestrel's own limit for <c>POST /candidates:resumes</c> (here 15 MB, see <see cref="SmallResumeBatchFactory"/>): a chunked body has no Content-Length, so only Kestrel's per-request limit can stop it.</summary>
public class KestrelResumeBatchBodyLimitTests : IClassFixture<SmallResumeBatchKestrelFactory>
{
    private readonly SmallResumeBatchKestrelFactory _factory;
    private readonly HttpClient _client;

    public KestrelResumeBatchBodyLimitTests(SmallResumeBatchKestrelFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task AChunkedResumeBatchBodyOverTheBatchLimit_Is413WithTheSpecBody_FromKestrelsOwnLimit()
    {
        var token = "hh_" + Guid.NewGuid().ToString("N");
        _factory.InsertToken(token, _factory.TenantId, null, integrationClientId: _factory.DefaultClientId);

        var boundary = "----hh-boundary";
        var head = Encoding.UTF8.GetBytes($"--{boundary}\r\nContent-Disposition: form-data; name=\"externalIds\"\r\n\r\nnobody\r\n--{boundary}\r\nContent-Disposition: form-data; name=\"files\"; filename=\"resume.pdf\"\r\nContent-Type: application/pdf\r\n\r\n");
        var content = new KestrelBodyLimitTests.ChunkedContent(SmallResumeBatchFactory.MaxBatchResumeBodyBytes + 1024 * 1024, "multipart/form-data", head);
        content.Headers.TryAddWithoutValidation("Content-Type", $"multipart/form-data; boundary={boundary}");
        var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/candidates:resumes") { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.TransferEncodingChunked = true;

        await KestrelBodyLimitTests.AssertPayloadTooLarge(await _client.SendAsync(request));
    }
}
