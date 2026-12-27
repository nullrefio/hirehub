using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Chat.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Chat.Services;

public interface IChatDeliveryService
{
    /// <summary>Posts one queued message: loads the channel, decrypts and re-validates its address, sends with up to
    /// <see cref="ChatDeliveryService.MaxRetries"/> retries for transient failures, and records the outcome on the channel
    /// (LastDeliveredAt on success, LastError otherwise). Never throws, except that cancellation stops it. Background-only.</summary>
    Task Deliver(Guid channelId, string payloadJson, CancellationToken cancellationToken);

    /// <summary>Sends <paramref name="payloadJson"/> to the channel's saved address without recording anything. One attempt when
    /// <paramref name="singleAttempt"/>, otherwise the full retry loop. Also used by the "Send test" button.</summary>
    Task<ChatSendResult> Post(TenantEntity.ChatChannel channel, string payloadJson, bool singleAttempt, CancellationToken cancellationToken);

    /// <summary>Writes the outcome onto the (tracked) channel: LastDeliveredAt and a cleared LastError on success, otherwise LastError.</summary>
    Task Record(TenantEntity.ChatChannel channel, ChatSendResult result, CancellationToken cancellationToken);
}

/// <summary>
/// The delivery half of Chunk 50b, run by the RestApi worker in a per-tenant scope. The address is decrypted only here and only for
/// the duration of the call; it is validated against the provider's allowlist again first (defence in depth: the stored value is
/// trusted no more than the typed one). The status written back never contains the address.
/// </summary>
[ScopedLifetime]
public class ChatDeliveryService(
    IServiceConfiguration serviceConfiguration,
    ISecretProtector secretProtector,
    IChatWebhookSender sender,
    IChatRetryDelay retryDelay)
    : ServiceBase(serviceConfiguration), IChatDeliveryService
{
    /// <summary>Retries after the first attempt, so at most four attempts in all.</summary>
    public const int MaxRetries = 3;

    public async Task Deliver(Guid channelId, string payloadJson, CancellationToken cancellationToken)
    {
        var channel = await TenantContext.ChatChannel.FirstOrDefaultAsync(x => x.Id == channelId, cancellationToken);
        if (channel is not { IsActive: true })
            return;

        var result = await Post(channel, payloadJson, singleAttempt: false, cancellationToken);
        await Record(channel, result, cancellationToken);
    }

    public async Task<ChatSendResult> Post(TenantEntity.ChatChannel channel, string payloadJson, bool singleAttempt, CancellationToken cancellationToken)
    {
        var url = secretProtector.Unprotect(channel.WebhookUrlProtected);
        if (url == null)
            return ChatSendResult.Permanent("The saved webhook address could not be read. Edit the channel and enter the address again.");

        if (!ChatWebhookUrlRules.TryParse(channel.Provider, url, out var uri, out var reason))
            return ChatSendResult.Permanent(reason ?? "The saved webhook address is not allowed.");

        ChatSendResult result = null!;
        for (var attempt = 0; attempt <= (singleAttempt ? 0 : MaxRetries); attempt++)
        {
            if (attempt > 0)
                await retryDelay.Wait(attempt, result.RetryAfter, cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            result = await SendSafely(uri, payloadJson, cancellationToken);
            if (result.Succeeded || !result.Retryable)
                break;
        }

        return result;
    }

    public async Task Record(TenantEntity.ChatChannel channel, ChatSendResult result, CancellationToken cancellationToken)
    {
        try
        {
            if (result.Succeeded)
            {
                channel.LastDeliveredAt = DateTime.UtcNow;
                channel.LastError = null;
            }
            else
            {
                var error = result.Error ?? "The message was not delivered.";
                channel.LastError = error.Length <= TenantEntity.ChatChannel.MaxLengthValues.LastError
                    ? error
                    : error[..TenantEntity.ChatChannel.MaxLengthValues.LastError];
                _logger.LogWarning("Chat delivery to channel {ChannelId} failed: {Error}", channel.Id, channel.LastError);
            }

            await TenantContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Could not record the outcome of a chat delivery for channel {ChannelId}.", channel.Id);
        }
    }

    private async Task<ChatSendResult> SendSafely(Uri uri, string payloadJson, CancellationToken cancellationToken)
    {
        try
        {
            return await sender.Send(uri, payloadJson, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The sender is not supposed to throw; if it does, say so without the exception text (it could name the address).
            _logger.LogError("Chat webhook sender threw {ExceptionType}.", ex.GetType().Name);
            return ChatSendResult.Transient("Unexpected error while sending.");
        }
    }
}
