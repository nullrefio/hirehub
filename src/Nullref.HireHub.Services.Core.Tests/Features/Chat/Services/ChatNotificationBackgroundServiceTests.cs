using Microsoft.Extensions.DependencyInjection;
using Nullref.Common.ModelBases;
using Nullref.HireHub.RestApi.BackgroundServices;
using Nullref.HireHub.Services.Core.Features.Chat.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Chat.Services;

/// <summary>Chunk 50b -- the worker opens a scope per queued post, points it at that post's tenant, survives a failing post, tells the
/// queue whether it is being drained, and does not let one slow webhook hold up the rest.</summary>
public class ChatNotificationBackgroundServiceTests
{
    private sealed class RecordingDelivery(IUserContextService userContext, List<(Guid TenantId, Guid ChannelId, string Payload)> calls, Func<Guid, Task>? gate, bool throwing) : IChatDeliveryService
    {
        public async Task Deliver(Guid channelId, string payloadJson, CancellationToken cancellationToken)
        {
            calls.Add((userContext.TenantId, channelId, payloadJson));
            if (gate != null) await gate(channelId);
            if (throwing) throw new InvalidOperationException("boom");
        }

        public Task<ChatSendResult> Post(TenantEntity.ChatChannel channel, string payloadJson, bool singleAttempt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task Record(TenantEntity.ChatChannel channel, ChatSendResult result, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private readonly List<(Guid TenantId, Guid ChannelId, string Payload)> _calls = [];
    private readonly ChatDeliveryQueue _queue = new();

    private ChatNotificationBackgroundService BuildWorker(bool throwing = false, Func<Guid, Task>? gate = null)
    {
        var services = new ServiceCollection();
        services.AddScoped<UserContextModel>();
        services.AddScoped<IUserContextService>(sp => sp.GetRequiredService<UserContextModel>());
        services.AddScoped<IChatDeliveryService>(sp => new RecordingDelivery(sp.GetRequiredService<IUserContextService>(), _calls, gate, throwing));
        return new ChatNotificationBackgroundService(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            _queue,
            NullLogger<ChatNotificationBackgroundService>.Instance);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(25);
    }

    [Fact]
    public async Task Process_RunsTheDeliveryInAScopeForThePostsTenant()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var channelA = Guid.NewGuid();
        var channelB = Guid.NewGuid();
        var worker = BuildWorker();

        await worker.Process(new ChatDelivery(tenantA, channelA, "{\"a\":1}"), CancellationToken.None);
        await worker.Process(new ChatDelivery(tenantB, channelB, "{\"b\":2}"), CancellationToken.None);

        Assert.Equal([(tenantA, channelA, "{\"a\":1}"), (tenantB, channelB, "{\"b\":2}")], _calls);
    }

    [Fact]
    public async Task Process_AFailingDeliveryIsSwallowed()
    {
        var worker = BuildWorker(throwing: true);

        await worker.Process(new ChatDelivery(Guid.NewGuid(), Guid.NewGuid(), "{}"), CancellationToken.None);
        await worker.Process(new ChatDelivery(Guid.NewGuid(), Guid.NewGuid(), "{}"), CancellationToken.None);

        Assert.Equal(2, _calls.Count);
    }

    [Fact]
    public async Task ExecuteAsync_MarksTheQueueAsDrained_DrainsIt_AndClearsTheMarkOnStop()
    {
        var worker = BuildWorker();
        Assert.False(_queue.IsConsumerRunning);
        Assert.False(_queue.TryEnqueue(new ChatDelivery(Guid.NewGuid(), Guid.NewGuid(), "{}")));

        await worker.StartAsync(CancellationToken.None);
        await WaitUntil(() => _queue.IsConsumerRunning);
        Assert.True(_queue.IsConsumerRunning);

        var tenant = Guid.NewGuid();
        Assert.True(_queue.TryEnqueue(new ChatDelivery(tenant, Guid.NewGuid(), "{}")));
        await WaitUntil(() => _calls.Count == 1);
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal(tenant, Assert.Single(_calls).TenantId);
        Assert.False(_queue.IsConsumerRunning);
        Assert.False(_queue.TryEnqueue(new ChatDelivery(Guid.NewGuid(), Guid.NewGuid(), "{}")));
    }

    [Fact]
    public async Task ASlowDelivery_DoesNotHoldUpTheOnesBehindIt()
    {
        var slowChannel = Guid.NewGuid();
        var fastChannel = Guid.NewGuid();
        var release = new TaskCompletionSource();
        var worker = BuildWorker(gate: channel => channel == slowChannel ? release.Task : Task.CompletedTask);

        await worker.StartAsync(CancellationToken.None);
        await WaitUntil(() => _queue.IsConsumerRunning);
        _queue.TryEnqueue(new ChatDelivery(Guid.NewGuid(), slowChannel, "{}"));
        _queue.TryEnqueue(new ChatDelivery(Guid.NewGuid(), fastChannel, "{}"));
        await WaitUntil(() => _calls.Count == 2);

        Assert.Contains(_calls, x => x.ChannelId == fastChannel);
        release.SetResult();
        await worker.StopAsync(CancellationToken.None);
    }
}
