using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Chat.Services;

namespace Nullref.HireHub.Hosting.Chat;

/// <summary>
/// The only code in HireHub that posts to a Slack / Teams webhook (Chunk 50b), and the repo's first use of
/// <see cref="IHttpClientFactory"/>. It uses the named client <see cref="ClientName"/> (see
/// <see cref="ChatRegistration.AddChatWebhookHttpClient"/>): 10 second timeout, redirects OFF, and no HTTP
/// logging at all, because the secret is part of the address and the default HttpClient logger would write it to the log.
/// The address is validated by ChatWebhookUrlRules before it gets here. This class never throws (except when the caller cancels) and
/// its error texts never contain the address or the response body beyond a short, plain error code such as Slack's
/// <c>invalid_token</c>.
/// </summary>
public class ChatWebhookSender(IHttpClientFactory httpClientFactory, ILogger<ChatWebhookSender> logger) : IChatWebhookSender
{
    public const string ClientName = "chat-webhooks";
    public const int TimeoutSeconds = 10;

    private static readonly Regex PlainErrorCode = new("^[A-Za-z0-9_ .:-]{1,60}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public async Task<ChatSendResult> Send(Uri webhook, string jsonBody, CancellationToken cancellationToken)
    {
        try
        {
            using var client = httpClientFactory.CreateClient(ClientName);
            using var request = new HttpRequestMessage(HttpMethod.Post, webhook)
            {
                Content = new StringContent(jsonBody, Encoding.UTF8, "application/json"),
            };
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            return await Classify(response, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ChatSendResult.Transient($"No answer within {TimeoutSeconds} seconds.");
        }
        catch (HttpRequestException)
        {
            return ChatSendResult.Transient("The server could not be reached.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Type name only: the message of some exceptions repeats the address.
            logger.LogError("Chat webhook post failed with {ExceptionType}.", ex.GetType().Name);
            return ChatSendResult.Transient("Unexpected error while sending.");
        }
    }

    private static async Task<ChatSendResult> Classify(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = (int)response.StatusCode;
        if (response.IsSuccessStatusCode)
            return ChatSendResult.Ok();

        if (status is >= 300 and < 400)
            return ChatSendResult.Permanent($"The address answered with a redirect ({status}); redirects are not followed, so the address is not a valid webhook.");

        var code = await ReadPlainErrorCode(response, cancellationToken);
        var described = code == null ? $"The service answered {status}." : $"The service answered {status} ({code}).";

        var transient = response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || status >= 500;
        if (!transient)
            return ChatSendResult.Permanent(described);

        TimeSpan? retryAfter = null;
        if (response.Headers.RetryAfter?.Delta is { } delta && delta > TimeSpan.Zero)
            retryAfter = delta;
        return ChatSendResult.Transient(described, retryAfter);
    }

    /// <summary>Slack answers a refusal with a short code ("no_service", "invalid_token"); that is useful and harmless. Anything that
    /// does not look like a short plain code (HTML, JSON, long text) is dropped rather than stored.</summary>
    private static async Task<string?> ReadPlainErrorCode(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var buffer = new byte[128];
            var read = await stream.ReadAsync(buffer, cancellationToken);
            var text = Encoding.UTF8.GetString(buffer, 0, read).Trim();
            return PlainErrorCode.IsMatch(text) ? text : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }
}
