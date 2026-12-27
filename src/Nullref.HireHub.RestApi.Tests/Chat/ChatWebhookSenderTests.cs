using System.Net;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Nullref.HireHub.Infrastructure;
using Nullref.HireHub.Hosting.Chat;
using Nullref.HireHub.Services.Core.Features.Chat.Services;

namespace Nullref.HireHub.RestApi.Tests.Chat;

/// <summary>Chunk 50b -- the HTTP half of chat delivery, driven only by fake handlers and a loopback listener (no real network).</summary>
public class ChatWebhookSenderTests
{
    private static readonly Uri Webhook = new("https://hooks.slack.com/services/T000/B000/SECRETSECRET");

    private sealed class FakeHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public List<(Uri Uri, string Body, string? ContentType)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!, await request.Content!.ReadAsStringAsync(cancellationToken), request.Content.Headers.ContentType?.MediaType));
            return await respond(request);
        }
    }

    private static (ChatWebhookSender Sender, FakeHandler Handler) Build(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond)
    {
        var handler = new FakeHandler(respond);
        var services = new ServiceCollection();
        services.AddChatWebhookHttpClient();
        services.AddHttpClient(ChatWebhookSender.ClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        var provider = services.BuildServiceProvider();
        return (new ChatWebhookSender(provider.GetRequiredService<IHttpClientFactory>(), NullLogger<ChatWebhookSender>.Instance), handler);
    }

    private static Task<HttpResponseMessage> Respond(HttpStatusCode status, string body = "") =>
        Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "text/plain") });

    [Fact]
    public async Task Success_PostsTheJsonBodyToTheAddress()
    {
        var (sender, handler) = Build(_ => Respond(HttpStatusCode.OK, "ok"));

        var result = await sender.Send(Webhook, "{\"text\":\"hi\"}", CancellationToken.None);

        Assert.True(result.Succeeded);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(Webhook, request.Uri);
        Assert.Equal("{\"text\":\"hi\"}", request.Body);
        Assert.Equal("application/json", request.ContentType);
    }

    [Fact]
    public async Task TeamsAcceptedStatus_CountsAsSuccess()
    {
        var (sender, _) = Build(_ => Respond(HttpStatusCode.Accepted));
        Assert.True((await sender.Send(Webhook, "{}", CancellationToken.None)).Succeeded);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task ClientErrors_ArePermanent(HttpStatusCode status)
    {
        var (sender, _) = Build(_ => Respond(status, "no_service"));

        var result = await sender.Send(Webhook, "{}", CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.False(result.Retryable);
        Assert.Contains(((int)status).ToString(), result.Error);
        Assert.Contains("no_service", result.Error);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task ServerErrorsAndThrottling_AreRetryable(HttpStatusCode status)
    {
        var (sender, _) = Build(_ => Respond(status));

        var result = await sender.Send(Webhook, "{}", CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.True(result.Retryable);
    }

    [Fact]
    public async Task TooManyRequests_PassesTheRetryAfterHintOn()
    {
        var (sender, _) = Build(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("") };
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(7));
            return Task.FromResult(response);
        });

        var result = await sender.Send(Webhook, "{}", CancellationToken.None);

        Assert.Equal(TimeSpan.FromSeconds(7), result.RetryAfter);
    }

    [Fact]
    public async Task ErrorBody_ThatIsNotAShortPlainCode_IsNotStored()
    {
        var (sender, _) = Build(_ => Respond(HttpStatusCode.BadRequest, "<html><body>echo https://hooks.slack.com/services/T000/B000/SECRETSECRET</body></html>"));

        var result = await sender.Send(Webhook, "{}", CancellationToken.None);

        Assert.DoesNotContain("html", result.Error);
        Assert.DoesNotContain("SECRETSECRET", result.Error);
    }

    [Fact]
    public async Task Redirect_IsPermanentAndNotFollowed()
    {
        var (sender, handler) = Build(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Found) { Content = new StringContent("") };
            response.Headers.Location = new Uri("https://evil.example/collect");
            return Task.FromResult(response);
        });

        var result = await sender.Send(Webhook, "{}", CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.False(result.Retryable);
        Assert.Contains("redirect", result.Error);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task NetworkFailure_IsRetryableAndDoesNotLeakTheAddress()
    {
        var (sender, _) = Build(_ => throw new HttpRequestException("Name resolution failed for hooks.slack.com/services/T000/B000/SECRETSECRET"));

        var result = await sender.Send(Webhook, "{}", CancellationToken.None);

        Assert.True(result.Retryable);
        Assert.DoesNotContain("SECRETSECRET", result.Error);
        Assert.DoesNotContain("hooks.slack.com", result.Error);
    }

    [Fact]
    public async Task ClientTimeout_IsRetryable()
    {
        var (sender, _) = Build(_ => throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout"));

        var result = await sender.Send(Webhook, "{}", CancellationToken.None);

        Assert.True(result.Retryable);
        Assert.Contains("No answer", result.Error);
    }

    [Fact]
    public async Task CallerCancellation_Propagates()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var (sender, _) = Build(_ => throw new OperationCanceledException(cts.Token));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sender.Send(Webhook, "{}", cts.Token));
    }

    [Fact]
    public void NamedClient_HasATenSecondTimeout()
    {
        var services = new ServiceCollection();
        services.AddChatWebhookHttpClient();
        var factory = services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>();

        Assert.Equal(TimeSpan.FromSeconds(10), factory.CreateClient(ChatWebhookSender.ClientName).Timeout);
    }

    [Fact]
    public async Task RealHandler_DoesNotFollowRedirects()
    {
        // A loopback listener stands in for the internet: it answers every request with a redirect to a second path and counts hits.
        using var listener = new HttpListener();
        var port = GetFreePort();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var hits = new List<string>();
        var serving = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await listener.GetContextAsync(); }
                catch (Exception) { return; }
                hits.Add(context.Request.Url!.AbsolutePath);
                context.Response.StatusCode = 302;
                context.Response.RedirectLocation = $"http://127.0.0.1:{port}/second";
                context.Response.Close();
            }
        });

        var services = new ServiceCollection();
        services.AddChatWebhookHttpClient();
        var sender = new ChatWebhookSender(services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>(), NullLogger<ChatWebhookSender>.Instance);

        var result = await sender.Send(new Uri($"http://127.0.0.1:{port}/first"), "{}", CancellationToken.None);
        listener.Stop();
        await serving;

        Assert.False(result.Succeeded);
        Assert.False(result.Retryable);
        Assert.Equal(["/first"], hits);
    }

    private static int GetFreePort()
    {
        var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }
}

public class DataProtectionSecretProtectorTests
{
    private static DataProtectionSecretProtector Build(IDataProtectionProvider provider, Guid tenantId) => new(provider, new UserContextModel { TenantId = tenantId });

    [Fact]
    public void RoundTrips_AndTheCiphertextDoesNotContainThePlainText()
    {
        var provider = new EphemeralDataProtectionProvider();
        var protector = Build(provider, Guid.NewGuid());

        var protectedText = protector.Protect("https://hooks.slack.com/services/T000/B000/SECRETSECRET");

        Assert.DoesNotContain("SECRETSECRET", protectedText);
        Assert.Equal("https://hooks.slack.com/services/T000/B000/SECRETSECRET", protector.Unprotect(protectedText));
    }

    [Fact]
    public void AnotherTenant_CannotReadIt()
    {
        var provider = new EphemeralDataProtectionProvider();
        var protectedText = Build(provider, Guid.NewGuid()).Protect("secret");

        Assert.Null(Build(provider, Guid.NewGuid()).Unprotect(protectedText));
    }

    [Fact]
    public void GarbageAndForeignKeys_ReturnNullInsteadOfThrowing()
    {
        var tenant = Guid.NewGuid();
        var protectedText = Build(new EphemeralDataProtectionProvider(), tenant).Protect("secret");

        Assert.Null(Build(new EphemeralDataProtectionProvider(), tenant).Unprotect(protectedText));
        Assert.Null(Build(new EphemeralDataProtectionProvider(), tenant).Unprotect("not-a-payload"));
    }
}
