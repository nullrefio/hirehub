using Nullref.HireHub.Services.Core.Features.Chat.Services;
using Nullref.HireHub.Services.Core.Features.Chat.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Chat;

/// <summary>Reversible stand-in for the Data Protection based protector: "enc:" plus the reversed text.</summary>
public sealed class FakeSecretProtector : ISecretProtector
{
    public string Protect(string plainText) => "enc:" + new string(plainText.Reverse().ToArray());

    public string? Unprotect(string protectedText)
        => protectedText.StartsWith("enc:", StringComparison.Ordinal) ? new string(protectedText[4..].Reverse().ToArray()) : null;
}

/// <summary>Records every post and answers from a script; the last scripted answer repeats. Never touches the network.</summary>
public sealed class FakeChatSender(params ChatSendResult[] script) : IChatWebhookSender
{
    public List<(Uri Uri, string Body)> Sent { get; } = [];
    public Exception? Throw { get; set; }

    public Task<ChatSendResult> Send(Uri webhook, string jsonBody, CancellationToken cancellationToken)
    {
        Sent.Add((webhook, jsonBody));
        if (Throw != null) throw Throw;
        var index = Math.Min(Sent.Count - 1, script.Length - 1);
        return Task.FromResult(script.Length == 0 ? ChatSendResult.Ok() : script[index]);
    }
}

public sealed class InstantRetryDelay : IChatRetryDelay
{
    public List<(int Retry, TimeSpan? RetryAfter)> Waits { get; } = [];

    public Task Wait(int retryNumber, TimeSpan? retryAfter, CancellationToken cancellationToken)
    {
        Waits.Add((retryNumber, retryAfter));
        return Task.CompletedTask;
    }
}

/// <summary>Counts what callers publish; used to prove each hook point fires (and that nothing fires when it should not).</summary>
public sealed class RecordingChatNotifier : IChatNotifier
{
    public List<ChatEvent> Events { get; } = [];
    public List<(Guid ChannelId, Guid TicketId, string? Template)> Posts { get; } = [];
    public string? PostResult { get; set; }
    public List<(Guid ChannelId, ChatMessage Message)> Messages { get; } = [];

    public Task Notify(ChatEvent chatEvent)
    {
        Events.Add(chatEvent);
        return Task.CompletedTask;
    }

    public Task<string?> PostToChannel(Guid channelId, Guid ticketId, string? messageTemplate)
    {
        Posts.Add((channelId, ticketId, messageTemplate));
        return Task.FromResult(PostResult);
    }

    public Task<string?> PostMessage(Guid channelId, ChatMessage message)
    {
        Messages.Add((channelId, message));
        return Task.FromResult(PostResult);
    }
}

public sealed class ThrowingChatQueue : IChatDeliveryQueue
{
    public bool TryEnqueue(ChatDelivery delivery) => throw new InvalidOperationException("queue exploded");
    public System.Threading.Channels.ChannelReader<ChatDelivery> Reader => throw new NotSupportedException();
    public bool IsConsumerRunning { get; set; } = true;
}
