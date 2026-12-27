using Nullref.HireHub.Services.Core.Features.Chat.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Chat.Services;

/// <summary>Chunk 50b -- ChatDeliveryService: decrypt, re-validate, send with backoff, record the outcome. Fake sender and instant delays.</summary>
public class ChatDeliveryServiceTests : TestBase
{
    private const string SlackUrl = "https://hooks.slack.com/services/T000/B000/SECRETabcdef";

    private readonly FakeSecretProtector _protector = new();
    private readonly InstantRetryDelay _delay = new();

    private ChatDeliveryService Build(FakeChatSender sender) => GetService<ChatDeliveryService>(_protector, sender, _delay);

    private Guid SeedChannel(string? storedUrl = SlackUrl, bool active = true, ChatProviderConstants provider = ChatProviderConstants.Slack, string? protectedOverride = null)
    {
        using var context = OpenTenantContext();
        var channel = new TenantEntity.ChatChannel
        {
            Name = $"c-{Guid.NewGuid():N}", Provider = provider, IsActive = active, WebhookUrlHint = "abcdef",
            WebhookUrlProtected = protectedOverride ?? _protector.Protect(storedUrl!),
            LastError = "old error",
        };
        context.ChatChannel.Add(channel);
        context.SaveChanges();
        return channel.Id;
    }

    private TenantEntity.ChatChannel Load(Guid id)
    {
        using var context = OpenTenantContext();
        return context.ChatChannel.Single(x => x.Id == id);
    }

    [Fact]
    public async Task Success_PostsToTheDecryptedAddress_AndRecordsIt()
    {
        var sender = new FakeChatSender(ChatSendResult.Ok());
        var id = SeedChannel();

        await Build(sender).Deliver(id, "{\"text\":\"hi\"}", CancellationToken.None);

        var sent = Assert.Single(sender.Sent);
        Assert.Equal(new Uri(SlackUrl), sent.Uri);
        Assert.Equal("{\"text\":\"hi\"}", sent.Body);
        var row = Load(id);
        Assert.NotNull(row.LastDeliveredAt);
        Assert.Null(row.LastError);
        Assert.Empty(_delay.Waits);
    }

    [Fact]
    public async Task TransientFailure_RetriesThreeTimesWithBackoffThenStoresTheError()
    {
        var sender = new FakeChatSender(ChatSendResult.Transient("The service answered 503."));
        var id = SeedChannel();

        await Build(sender).Deliver(id, "{}", CancellationToken.None);

        Assert.Equal(1 + ChatDeliveryService.MaxRetries, sender.Sent.Count);
        Assert.Equal([1, 2, 3], _delay.Waits.Select(x => x.Retry));
        var row = Load(id);
        Assert.Equal("The service answered 503.", row.LastError);
        Assert.Null(row.LastDeliveredAt);
    }

    [Fact]
    public async Task ATransientFailureFollowedBySuccess_StopsRetryingAndClearsTheError()
    {
        var sender = new FakeChatSender(ChatSendResult.Transient("The service answered 429.", TimeSpan.FromSeconds(5)), ChatSendResult.Ok());
        var id = SeedChannel();

        await Build(sender).Deliver(id, "{}", CancellationToken.None);

        Assert.Equal(2, sender.Sent.Count);
        Assert.Equal([(1, (TimeSpan?)TimeSpan.FromSeconds(5))], _delay.Waits);
        Assert.Null(Load(id).LastError);
        Assert.NotNull(Load(id).LastDeliveredAt);
    }

    [Fact]
    public async Task PermanentFailure_IsNotRetried()
    {
        var sender = new FakeChatSender(ChatSendResult.Permanent("The service answered 404 (no_service)."));
        var id = SeedChannel();

        await Build(sender).Deliver(id, "{}", CancellationToken.None);

        Assert.Single(sender.Sent);
        Assert.Empty(_delay.Waits);
        Assert.Equal("The service answered 404 (no_service).", Load(id).LastError);
    }

    [Fact]
    public async Task ASenderThatThrows_IsTreatedAsATransientFailure_WithoutTheExceptionText()
    {
        var sender = new FakeChatSender { Throw = new InvalidOperationException("boom " + SlackUrl) };
        var id = SeedChannel();

        await Build(sender).Deliver(id, "{}", CancellationToken.None);

        Assert.Equal(1 + ChatDeliveryService.MaxRetries, sender.Sent.Count);
        var error = Load(id).LastError!;
        Assert.DoesNotContain("SECRET", error);
        Assert.DoesNotContain("hooks.slack.com", error);
    }

    [Fact]
    public async Task ASwitchedOffOrDeletedChannel_SendsNothing()
    {
        var sender = new FakeChatSender();
        var off = SeedChannel(active: false);

        await Build(sender).Deliver(off, "{}", CancellationToken.None);
        await Build(sender).Deliver(Guid.NewGuid(), "{}", CancellationToken.None);

        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task AnUnreadableSavedAddress_SendsNothing_AndSaysHowToFixIt()
    {
        var sender = new FakeChatSender();
        var id = SeedChannel(protectedOverride: "not-decryptable");

        await Build(sender).Deliver(id, "{}", CancellationToken.None);

        Assert.Empty(sender.Sent);
        Assert.Contains("could not be read", Load(id).LastError);
    }

    [Theory]
    [InlineData("https://evil.example/services/T/B/x")]
    [InlineData("http://hooks.slack.com/services/T/B/x")]
    [InlineData("https://169.254.169.254/latest")]
    public async Task AStoredAddressThatIsNotAllowedAnyMore_IsNeverCalled(string storedUrl)
    {
        var sender = new FakeChatSender();
        var id = SeedChannel(storedUrl);

        await Build(sender).Deliver(id, "{}", CancellationToken.None);

        Assert.Empty(sender.Sent);
        var error = Load(id).LastError!;
        Assert.NotEqual("old error", error);
        Assert.DoesNotContain("evil.example", error);
    }

    [Fact]
    public async Task ALongError_IsCutToTheColumnLength()
    {
        var sender = new FakeChatSender(ChatSendResult.Permanent(new string('x', 1000)));
        var id = SeedChannel();

        await Build(sender).Deliver(id, "{}", CancellationToken.None);

        Assert.Equal(TenantEntity.ChatChannel.MaxLengthValues.LastError, Load(id).LastError!.Length);
    }

    [Fact]
    public async Task Cancellation_StopsTheRetryLoop()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var sender = new FakeChatSender(ChatSendResult.Transient("x"));
        var id = SeedChannel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Build(sender).Deliver(id, "{}", cts.Token));
    }
}
