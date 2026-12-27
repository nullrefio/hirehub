using System.Collections.Concurrent;
using Nullref.HireHub.Services.Core.Features.Chat.Services;

namespace Nullref.HireHub.RestApi.BackgroundServices;

/// <summary>
/// Drains <see cref="IChatDeliveryQueue"/> and posts each message to Slack / Teams (Chunk 50b), so no HTTP call to a chat product
/// is ever made on a request thread. Same DI-lifetime shape as <see cref="CandidateLinkBackgroundService"/>: a singleton that takes
/// only <see cref="IServiceScopeFactory"/> and opens one fresh scope per message, setting the tenant first so the scoped
/// TenantDataContext resolves the right schema. Up to <see cref="MaxConcurrent"/> messages are in flight at once, so one dead webhook
/// (which retries for about a minute) does not hold up the others. A failure is logged (channel id only, never the address or the
/// text) and never stops the loop.
///
/// While this service runs it sets <see cref="IChatDeliveryQueue.IsConsumerRunning"/>; a host without it (the Integration API)
/// therefore never queues anything. There is no distributed lock and no outbox: this must run in exactly one host, and queued
/// posts are lost if the process stops (version 1 accepts that).
/// </summary>
public class ChatNotificationBackgroundService(
    IServiceScopeFactory scopeFactory,
    IChatDeliveryQueue queue,
    ILogger<ChatNotificationBackgroundService> logger)
    : BackgroundService
{
    public const int MaxConcurrent = 4;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var gate = new SemaphoreSlim(MaxConcurrent);
        var running = new ConcurrentDictionary<Task, byte>();
        queue.IsConsumerRunning = true;
        try
        {
            await foreach (var delivery in queue.Reader.ReadAllAsync(stoppingToken))
            {
                await gate.WaitAsync(stoppingToken);
                var task = Task.Run(async () =>
                {
                    try
                    {
                        await Process(delivery, stoppingToken);
                    }
                    finally
                    {
                        gate.Release();
                    }
                }, CancellationToken.None);
                running[task] = 0;
                _ = task.ContinueWith(t => running.TryRemove(t, out _), TaskScheduler.Default);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
        finally
        {
            queue.IsConsumerRunning = false;
            try
            {
                await Task.WhenAll(running.Keys);
            }
            catch (Exception)
            {
                // Each task already logged its own failure.
            }
        }
    }

    /// <summary><c>internal</c> so Services.Core.Tests can drive one message without a running host.</summary>
    internal async Task Process(ChatDelivery delivery, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();

            var userContext = scope.ServiceProvider.GetRequiredService<IUserContextService>();
            userContext.TenantId = delivery.TenantId;

            var service = scope.ServiceProvider.GetRequiredService<IChatDeliveryService>();
            await service.Deliver(delivery.ChannelId, delivery.PayloadJson, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutting down; the message is lost, as documented.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "ChatNotificationBackgroundService: delivery to channel {ChannelId} of tenant {TenantId} failed; continuing.", delivery.ChannelId, delivery.TenantId);
        }
    }
}
