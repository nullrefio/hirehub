using System.Threading.Channels;

namespace Nullref.HireHub.Services.Core.Features.Chat.Services;

/// <summary>Encrypts the small secrets HireHub must be able to read back (today: chat webhook addresses). The real implementation
/// lives in RestApi (ASP.NET Data Protection, one purpose string per tenant); Services.Core only knows this shape, so tests use a
/// fake and the Integration API host never needs the key ring.</summary>
public interface ISecretProtector
{
    string Protect(string plainText);

    /// <summary>Null when the text cannot be decrypted (a lost or rotated key, or tampering). Never throws for bad input.</summary>
    string? Unprotect(string protectedText);
}

/// <summary>How one attempt to post to a webhook ended.</summary>
/// <param name="Succeeded">The product accepted the message (2xx).</param>
/// <param name="Retryable">Worth trying again (timeouts, network errors, 429, 5xx); false for a permanent refusal (404, 400, 403, any redirect).</param>
/// <param name="Error">Short reason for a failure. Must never contain the webhook address.</param>
/// <param name="RetryAfter">The product's own "try again in" hint, when it gave one.</param>
public sealed record ChatSendResult(bool Succeeded, bool Retryable, string? Error, TimeSpan? RetryAfter = null)
{
    public static ChatSendResult Ok() => new(true, false, null);
    public static ChatSendResult Permanent(string error) => new(false, false, error);
    public static ChatSendResult Transient(string error, TimeSpan? retryAfter = null) => new(false, true, error, retryAfter);
}

/// <summary>The one place that touches the network for chat posts. Implemented in RestApi on the named <c>chat-webhooks</c> HTTP
/// client (10 second timeout, no redirects); tests supply a fake, so nothing in the test projects ever calls out. Must not throw.</summary>
public interface IChatWebhookSender
{
    Task<ChatSendResult> Send(Uri webhook, string jsonBody, CancellationToken cancellationToken);
}

/// <summary>Waits between delivery attempts. A singleton so tests can replace it with something instant.</summary>
public interface IChatRetryDelay
{
    /// <param name="retryNumber">1 for the wait before the first retry, 2 before the second, and so on.</param>
    Task Wait(int retryNumber, TimeSpan? retryAfter, CancellationToken cancellationToken);
}

[SingletonLifetime]
public class ChatRetryDelay : IChatRetryDelay
{
    private static readonly TimeSpan[] Backoff = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];
    private static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(60);

    public Task Wait(int retryNumber, TimeSpan? retryAfter, CancellationToken cancellationToken)
    {
        var delay = Backoff[Math.Clamp(retryNumber, 1, Backoff.Length) - 1];
        if (retryAfter is { } hint && hint > delay)
            delay = hint > MaxRetryAfter ? MaxRetryAfter : hint;
        return Task.Delay(delay, cancellationToken);
    }
}

/// <summary>One queued post: the tenant, the channel, and the finished JSON body (built at publish time, so the queue holds no
/// candidate data beyond what the channel's own name switch allowed).</summary>
public sealed record ChatDelivery(Guid TenantId, Guid ChannelId, string PayloadJson);

public interface IChatDeliveryQueue
{
    /// <summary>Queues a post without blocking. False when nothing is draining the queue (the host runs no worker) or it is full;
    /// the post is then dropped, never waited for.</summary>
    bool TryEnqueue(ChatDelivery delivery);

    /// <summary>The consuming side, read by the single background worker.</summary>
    ChannelReader<ChatDelivery> Reader { get; }

    /// <summary>Set by the worker when it starts and cleared when it stops. Without it posts are refused, so a host that has no
    /// worker (the Integration API) never fills a queue nobody empties.</summary>
    bool IsConsumerRunning { get; set; }
}

/// <summary>
/// The in-process hand-off between the request thread (which only decides what to post and enqueues it) and the worker that does
/// the HTTP call (RestApi ChatNotificationBackgroundService). Bounded, drops new posts when full. Singleton, so it holds no scoped
/// dependency. Version 1 deliberately accepts losing queued posts on a restart; a proper outbox is planned with the Integration
/// API webhooks.
/// </summary>
[SingletonLifetime]
public class ChatDeliveryQueue : IChatDeliveryQueue
{
    public const int Capacity = 500;

    private readonly Channel<ChatDelivery> _channel = Channel.CreateBounded<ChatDelivery>(
        new BoundedChannelOptions(Capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
        });

    private volatile bool _consumerRunning;

    public bool IsConsumerRunning
    {
        get => _consumerRunning;
        set => _consumerRunning = value;
    }

    public bool TryEnqueue(ChatDelivery delivery) => _consumerRunning && _channel.Writer.TryWrite(delivery);

    public ChannelReader<ChatDelivery> Reader => _channel.Reader;
}
