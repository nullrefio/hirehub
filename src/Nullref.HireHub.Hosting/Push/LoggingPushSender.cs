using System.Collections.Concurrent;

namespace Nullref.HireHub.Hosting.Push;

/// <summary>
/// The sender used when Firebase is not configured (development) and the fake in tests: it sends nothing, logs only that a push would have gone out
/// (no token, no text) and remembers what it was given in <see cref="Sent"/>. Set <see cref="Outcome"/> (or <see cref="OutcomeFor"/>) to make it
/// answer with an invalid token or a failure.
/// </summary>
public sealed class LoggingPushSender(ILogger<LoggingPushSender> logger) : IPushSender
{
    public ConcurrentQueue<PushMessage> Sent { get; } = new();

    public PushSendOutcome Outcome { get; set; } = PushSendOutcome.Sent;

    /// <summary>When set, decides the outcome per message (overrides <see cref="Outcome"/>).</summary>
    public Func<PushMessage, PushSendOutcome>? OutcomeFor { get; set; }

    public Task<PushSendOutcome> Send(PushMessage message, CancellationToken cancellationToken)
    {
        var outcome = OutcomeFor?.Invoke(message) ?? Outcome;
        Sent.Enqueue(message);
        logger.LogInformation("Push not sent (Firebase is not configured): type {Type}, outcome {Outcome}.", message.Data.GetValueOrDefault("type"), outcome);
        return Task.FromResult(outcome);
    }
}
