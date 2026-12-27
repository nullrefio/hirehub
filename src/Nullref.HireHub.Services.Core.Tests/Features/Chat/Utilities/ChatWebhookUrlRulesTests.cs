using Nullref.HireHub.Services.Core.Features.Chat.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Chat.Utilities;

/// <summary>Chunk 50b -- the SSRF allowlist. Every rejected shape here is a way to make the server call somewhere it must not.</summary>
public class ChatWebhookUrlRulesTests
{
    [Theory]
    [InlineData(ChatProviderConstants.Slack, "https://hooks.slack.com/services/T000/B000/abcdef")]
    [InlineData(ChatProviderConstants.Slack, "https://HOOKS.SLACK.COM/services/T000/B000/abcdef")]
    [InlineData(ChatProviderConstants.Slack, "https://hooks.slack.com:443/services/T000/B000/abcdef")]
    [InlineData(ChatProviderConstants.Teams, "https://contoso.webhook.office.com/webhookb2/abc@def/IncomingWebhook/ghi/jkl")]
    [InlineData(ChatProviderConstants.Teams, "https://prod-12.westus.logic.azure.com:443/workflows/abc/triggers/manual/paths/invoke?api-version=2016-06-01&sig=xyz")]
    [InlineData(ChatProviderConstants.Teams, "https://a.b.logic.azure.com/workflows/abc")]
    public void AcceptsTheProvidersOwnHosts(ChatProviderConstants provider, string url)
        => Assert.Null(ChatWebhookUrlRules.Validate(provider, url));

    [Theory]
    // scheme
    [InlineData(ChatProviderConstants.Slack, "http://hooks.slack.com/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "ftp://hooks.slack.com/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "//hooks.slack.com/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "hooks.slack.com/services/T/B/x")]
    // other hosts, including look-alikes
    [InlineData(ChatProviderConstants.Slack, "https://evil.example/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "https://hooks.slack.com.evil.example/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "https://evilhooks.slack.com/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "https://sub.hooks.slack.com/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "https://slack.com/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "https://hooks.slack.com./services/T/B/x")]
    [InlineData(ChatProviderConstants.Teams, "https://webhook.office.com/x")]
    [InlineData(ChatProviderConstants.Teams, "https://evilwebhook.office.com/x")]
    [InlineData(ChatProviderConstants.Teams, "https://webhook.office.com.evil.example/x")]
    [InlineData(ChatProviderConstants.Teams, "https://logic.azure.com/x")]
    [InlineData(ChatProviderConstants.Teams, "https://contoso.logic.azure.com.evil.example/x")]
    // provider mix-up
    [InlineData(ChatProviderConstants.Slack, "https://contoso.webhook.office.com/webhookb2/x")]
    [InlineData(ChatProviderConstants.Teams, "https://hooks.slack.com/services/T/B/x")]
    // internal targets
    [InlineData(ChatProviderConstants.Slack, "https://localhost/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "https://127.0.0.1/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "https://[::1]/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "https://169.254.169.254/latest/meta-data")]
    [InlineData(ChatProviderConstants.Slack, "https://2130706433/services/T/B/x")]
    [InlineData(ChatProviderConstants.Teams, "https://10.0.0.5/workflows/x")]
    // credentials, ports, parser tricks
    [InlineData(ChatProviderConstants.Slack, "https://hooks.slack.com@evil.example/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "https://user:pw@hooks.slack.com/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "https://hooks.slack.com:8443/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "https://hooks.slack.com\\@evil.example/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "https://evil.example\\.hooks.slack.com/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "https://hooks.slack.com/services/T/B/x y")]
    [InlineData(ChatProviderConstants.Slack, "https://hooks.slack.com/services/T/B/x\n")]
    [InlineData(ChatProviderConstants.Slack, "https://höoks.slack.com/services/T/B/x")]
    [InlineData(ChatProviderConstants.Slack, "https://hooks.slack.com")]
    [InlineData(ChatProviderConstants.Slack, "https://hooks.slack.com/")]
    [InlineData(ChatProviderConstants.Slack, "")]
    [InlineData(ChatProviderConstants.Slack, "   ")]
    [InlineData(ChatProviderConstants.Slack, null)]
    public void RejectsEverythingElse(ChatProviderConstants provider, string? url)
        => Assert.NotNull(ChatWebhookUrlRules.Validate(provider, url));

    [Fact]
    public void RejectsAnAddressLongerThanTheLimit()
        => Assert.NotNull(ChatWebhookUrlRules.Validate(ChatProviderConstants.Slack, "https://hooks.slack.com/" + new string('a', ChatWebhookUrlRules.MaxLength)));

    [Fact]
    public void ErrorMessagesNeverRepeatTheAddress()
    {
        var secret = "https://evil.example/SECRETPART";
        Assert.DoesNotContain("SECRETPART", ChatWebhookUrlRules.Validate(ChatProviderConstants.Slack, secret));
        Assert.DoesNotContain("evil.example", ChatWebhookUrlRules.Validate(ChatProviderConstants.Slack, secret));
    }

    [Fact]
    public void Hint_IsTheLastSixCharacters()
    {
        Assert.Equal("abcdef", ChatWebhookUrlRules.Hint("https://hooks.slack.com/services/T/B/xyzabcdef"));
        Assert.Equal("abc", ChatWebhookUrlRules.Hint("abc"));
    }
}
