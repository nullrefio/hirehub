using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Chat.Models;
using Nullref.HireHub.Services.Core.Features.Chat.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Chat.Services;

/// <summary>Chunk 50b -- channel CRUD and "Send test". The webhook address is a secret: stored encrypted, checked against the
/// allowlist, never returned beyond its last six characters.</summary>
public class ChatChannelServiceTests : TestBase
{
    private const string SlackUrl = "https://hooks.slack.com/services/T000/B000/SECRETabcdef";
    private const string TeamsUrl = "https://contoso.webhook.office.com/webhookb2/abc/IncomingWebhook/ghi/SECRETuvwxyz";

    private readonly FakeChatSender _sender = new();
    private readonly FakeSecretProtector _protector = new();

    private ChatChannelService Build()
        => GetService<ChatChannelService>(_protector, GetService<ChatDeliveryService>(_protector, _sender, new InstantRetryDelay()));

    private static SaveChatChannelModel Model(string name = "Recruiting", ChatProviderConstants provider = ChatProviderConstants.Slack, string? url = SlackUrl) => new()
    {
        Name = name,
        Provider = provider,
        WebhookUrl = url,
        Events = [ChatEventKindConstants.NewApplication, ChatEventKindConstants.OfferAccepted],
    };

    private TenantEntity.ChatChannel Load(Guid id)
    {
        using var context = OpenTenantContext();
        return context.ChatChannel.Single(x => x.Id == id);
    }

    [Fact]
    public async Task Create_StoresTheAddressEncrypted_AndReturnsOnlyTheLastSixCharacters()
    {
        var created = await Build().Create(Model());

        var row = Load(created.Id);
        Assert.NotEqual(SlackUrl, row.WebhookUrlProtected);
        Assert.DoesNotContain("SECRETabcdef", row.WebhookUrlProtected);
        Assert.Equal(SlackUrl, _protector.Unprotect(row.WebhookUrlProtected));
        Assert.Equal("abcdef", created.WebhookUrlHint);
        Assert.Equal(row.WebhookUrlHint, created.WebhookUrlHint);
        Assert.Equal([ChatEventKindConstants.NewApplication, ChatEventKindConstants.OfferAccepted], created.Events);
        Assert.True(created.IncludeCandidateNames);
        Assert.True(created.IsActive);
        Assert.Null(created.LastError);
    }

    [Fact]
    public async Task NoModelReturnedByTheService_CarriesTheAddress()
    {
        var service = Build();
        var created = await service.Create(Model());

        var everything = System.Text.Json.JsonSerializer.Serialize(new object[] { created, await service.Get(created.Id), await service.List() });

        Assert.DoesNotContain("hooks.slack.com", everything);
        Assert.DoesNotContain("SECRET", everything);
    }

    [Theory]
    [InlineData("https://evil.example/services/T/B/x")]
    [InlineData("http://hooks.slack.com/services/T/B/x")]
    [InlineData("https://hooks.slack.com@evil.example/services/T/B/x")]
    [InlineData("https://127.0.0.1/services/T/B/x")]
    public async Task Create_RejectsAnAddressOutsideTheAllowlist_With422OnTheField(string url)
    {
        var ex = await Assert.ThrowsAsync<RequestValidationException>(() => Build().Create(Model(url: url)));

        Assert.True(ex.Errors.ContainsKey("WebhookUrl"));
        Assert.DoesNotContain(url, string.Join(" ", ex.Errors.Values.SelectMany(x => x).Select(e => e.Message)));
        using var context = OpenTenantContext();
        Assert.Empty(context.ChatChannel);
    }

    [Fact]
    public async Task Create_RejectsATeamsAddressForASlackChannel()
        => await Assert.ThrowsAsync<RequestValidationException>(() => Build().Create(Model(url: TeamsUrl)));

    [Fact]
    public async Task Create_RequiresAnAddress()
    {
        await Assert.ThrowsAsync<RequestValidationException>(() => Build().Create(Model(url: null)));
        await Assert.ThrowsAsync<RequestValidationException>(() => Build().Create(Model(url: "  ")));
    }

    [Fact]
    public async Task Create_RejectsADuplicateNameIgnoringCase()
    {
        var service = Build();
        await service.Create(Model("Recruiting"));

        await Assert.ThrowsAsync<RequestValidationException>(() => service.Create(Model("recruiting")));
    }

    [Fact]
    public async Task Create_RejectsUnknownEventsAndEmptyNames()
    {
        var bad = Model();
        bad.Events = [(ChatEventKindConstants)99];
        await Assert.ThrowsAsync<RequestValidationException>(() => Build().Create(bad));
        await Assert.ThrowsAsync<RequestValidationException>(() => Build().Create(Model(" ")));
    }

    [Fact]
    public async Task Create_CapsTheNumberOfChannels()
    {
        var service = Build();
        for (var i = 0; i < ChatChannelService.MaxChannels; i++)
            await service.Create(Model($"Channel {i}"));

        await Assert.ThrowsAsync<RequestValidationException>(() => service.Create(Model("One too many")));
    }

    [Fact]
    public async Task Update_WithABlankAddress_KeepsTheSavedOne()
    {
        var service = Build();
        var created = await service.Create(Model());
        var before = Load(created.Id).WebhookUrlProtected;

        var update = Model("Renamed", url: null);
        update.IncludeCandidateNames = false;
        update.Events = [ChatEventKindConstants.CandidateHired];
        var updated = await service.Update(created.Id, update);

        var row = Load(created.Id);
        Assert.Equal(before, row.WebhookUrlProtected);
        Assert.Equal("abcdef", updated.WebhookUrlHint);
        Assert.Equal("Renamed", row.Name);
        Assert.False(row.IncludeCandidateNames);
        Assert.Equal([ChatEventKindConstants.CandidateHired], row.Events);
    }

    [Fact]
    public async Task Update_WithANewAddress_ReplacesItAndClearsTheOldError()
    {
        Guid id;
        using (var context = OpenTenantContext())
        {
            var row = new TenantEntity.ChatChannel
            {
                Name = "Old", Provider = ChatProviderConstants.Slack, WebhookUrlProtected = _protector.Protect(SlackUrl),
                WebhookUrlHint = "abcdef", LastError = "The service answered 404.",
            };
            context.ChatChannel.Add(row);
            context.SaveChanges();
            id = row.Id;
        }

        var updated = await Build().Update(id, Model(url: "https://hooks.slack.com/services/T111/B111/NEWNEW"));

        Assert.Equal("NEWNEW", updated.WebhookUrlHint);
        Assert.Null(updated.LastError);
        Assert.Equal("https://hooks.slack.com/services/T111/B111/NEWNEW", _protector.Unprotect(Load(id).WebhookUrlProtected));
    }

    [Fact]
    public async Task Update_ChangingTheProviderWithoutANewAddress_IsRefused_BecauseTheSavedAddressIsForTheOtherProduct()
    {
        var service = Build();
        var created = await service.Create(Model());

        var ex = await Assert.ThrowsAsync<RequestValidationException>(() => service.Update(created.Id, Model(provider: ChatProviderConstants.Teams, url: null)));

        Assert.True(ex.Errors.ContainsKey("WebhookUrl"));
        Assert.Equal(ChatProviderConstants.Slack, Load(created.Id).Provider);
    }

    [Fact]
    public async Task Update_ChangingTheProviderWithAMatchingNewAddress_Works()
    {
        var service = Build();
        var created = await service.Create(Model());

        var updated = await service.Update(created.Id, Model(provider: ChatProviderConstants.Teams, url: TeamsUrl));

        Assert.Equal(ChatProviderConstants.Teams, updated.Provider);
        Assert.Equal("uvwxyz", updated.WebhookUrlHint);
    }

    [Fact]
    public async Task Update_KeepingAnUnreadableSavedAddress_AsksForANewOne()
    {
        Guid id;
        using (var context = OpenTenantContext())
        {
            var row = new TenantEntity.ChatChannel { Name = "Old", Provider = ChatProviderConstants.Slack, WebhookUrlProtected = "garbage", WebhookUrlHint = "abcdef" };
            context.ChatChannel.Add(row);
            context.SaveChanges();
            id = row.Id;
        }

        await Assert.ThrowsAsync<RequestValidationException>(() => Build().Update(id, Model(url: null)));
    }

    [Fact]
    public async Task Update_AllowsKeepingTheSameNameOnItself_ButNotAnotherChannelsName()
    {
        var service = Build();
        var first = await service.Create(Model("First"));
        await service.Create(Model("Second"));

        await service.Update(first.Id, Model("First", url: null));
        await Assert.ThrowsAsync<RequestValidationException>(() => service.Update(first.Id, Model("SECOND", url: null)));
    }

    [Fact]
    public async Task ListAndGet_AreSortedAndNotFoundIsNotFound()
    {
        var service = Build();
        await service.Create(Model("Beta"));
        await service.Create(Model("Alpha"));

        Assert.Equal(["Alpha", "Beta"], (await service.List()).Items.Select(x => x.Name));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.Get(Guid.NewGuid()));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.Update(Guid.NewGuid(), Model()));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.Delete(Guid.NewGuid()));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => service.Test(Guid.NewGuid()));
    }

    [Fact]
    public async Task Delete_RemovesTheChannel()
    {
        var service = Build();
        var created = await service.Create(Model());

        await service.Delete(created.Id);

        using var context = OpenTenantContext();
        Assert.Empty(context.ChatChannel);
    }

    [Fact]
    public async Task Test_SendsOneMessageInOneAttempt_AndRecordsSuccess()
    {
        var service = Build();
        var created = await service.Create(Model());

        var result = await service.Test(created.Id);

        Assert.True(result.Succeeded);
        Assert.Null(result.Error);
        var sent = Assert.Single(_sender.Sent);
        Assert.Equal(new Uri(SlackUrl), sent.Uri);
        Assert.Contains("HireHub test message", sent.Body);
        Assert.NotNull(result.Channel.LastDeliveredAt);
        Assert.NotNull(Load(created.Id).LastDeliveredAt);
        Assert.Null(Load(created.Id).LastError);
    }

    [Fact]
    public async Task Test_ARefusalIsReportedAndRecorded_WithoutRetrying()
    {
        var sender = new FakeChatSender(ChatSendResult.Transient("The service answered 503."));
        var service = GetService<ChatChannelService>(_protector, GetService<ChatDeliveryService>(_protector, sender, new InstantRetryDelay()));
        var created = await service.Create(Model());

        var result = await service.Test(created.Id);

        Assert.False(result.Succeeded);
        Assert.Equal("The service answered 503.", result.Error);
        Assert.Single(sender.Sent);
        Assert.Equal("The service answered 503.", Load(created.Id).LastError);
        Assert.Null(Load(created.Id).LastDeliveredAt);
    }

    [Fact]
    public async Task Test_ATeamsChannelGetsAnAdaptiveCard()
    {
        var service = Build();
        var created = await service.Create(Model("Teams", ChatProviderConstants.Teams, TeamsUrl));

        await service.Test(created.Id);

        Assert.Contains("application/vnd.microsoft.card.adaptive", Assert.Single(_sender.Sent).Body);
    }
}
