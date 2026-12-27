using System.Text.Json.Nodes;
using Nullref.HireHub.Services.Core.Features.Chat.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Chat.Utilities;

/// <summary>Chunk 50b -- the two payload shapes, pinned as golden JSON so an accidental change to what is posted is a red test.</summary>
public class ChatPayloadBuilderTests
{
    private static readonly ChatMessage Full = new(
        "New application",
        [new ChatField("Candidate", "Ada Lovelace"), new ChatField("Job", "Staff Engineer"), new ChatField("Stage", "Applied")],
        "https://app.example.com/tickets/11111111-1111-1111-1111-111111111111");

    [Fact]
    public void Slack_GoldenJson()
    {
        const string expected = "{\"text\":\"New application - Candidate: Ada Lovelace - Job: Staff Engineer - Stage: Applied\","
            + "\"blocks\":[{\"type\":\"header\",\"text\":{\"type\":\"plain_text\",\"text\":\"New application\"}},"
            + "{\"type\":\"section\",\"fields\":[{\"type\":\"mrkdwn\",\"text\":\"*Candidate*\\nAda Lovelace\"},{\"type\":\"mrkdwn\",\"text\":\"*Job*\\nStaff Engineer\"},{\"type\":\"mrkdwn\",\"text\":\"*Stage*\\nApplied\"}]},"
            + "{\"type\":\"actions\",\"elements\":[{\"type\":\"button\",\"text\":{\"type\":\"plain_text\",\"text\":\"Open in HireHub\"},\"url\":\"https://app.example.com/tickets/11111111-1111-1111-1111-111111111111\"}]}]}";

        Assert.Equal(expected, ChatPayloadBuilder.Build(ChatProviderConstants.Slack, Full));
    }

    [Fact]
    public void Teams_GoldenJson()
    {
        const string expected = "{\"type\":\"message\",\"attachments\":[{\"contentType\":\"application/vnd.microsoft.card.adaptive\",\"content\":"
            + "{\"$schema\":\"http://adaptivecards.io/schemas/adaptive-card.json\",\"type\":\"AdaptiveCard\",\"version\":\"1.4\",\"body\":["
            + "{\"type\":\"TextBlock\",\"text\":\"New application\",\"weight\":\"Bolder\",\"size\":\"Medium\",\"wrap\":true},"
            + "{\"type\":\"FactSet\",\"facts\":[{\"title\":\"Candidate\",\"value\":\"Ada Lovelace\"},{\"title\":\"Job\",\"value\":\"Staff Engineer\"},{\"title\":\"Stage\",\"value\":\"Applied\"}]}],"
            + "\"actions\":[{\"type\":\"Action.OpenUrl\",\"title\":\"Open in HireHub\",\"url\":\"https://app.example.com/tickets/11111111-1111-1111-1111-111111111111\"}]}}]}";

        Assert.Equal(expected, ChatPayloadBuilder.Build(ChatProviderConstants.Teams, Full));
    }

    [Fact]
    public void WithoutALink_BothPayloadsHaveNoButton()
    {
        var message = Full with { LinkUrl = null };

        Assert.DoesNotContain("actions", ChatPayloadBuilder.Build(ChatProviderConstants.Slack, message));
        Assert.DoesNotContain("actions", ChatPayloadBuilder.Build(ChatProviderConstants.Teams, message));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("not a url")]
    public void ANonWebLink_IsLeftOut(string link)
    {
        var message = Full with { LinkUrl = link };

        Assert.DoesNotContain("actions", ChatPayloadBuilder.Build(ChatProviderConstants.Slack, message));
        Assert.DoesNotContain("Action.OpenUrl", ChatPayloadBuilder.Build(ChatProviderConstants.Teams, message));
    }

    [Fact]
    public void Slack_EscapesMarkupSoATitleCannotPingTheChannel()
    {
        var message = new ChatMessage("Automation", [new ChatField("Job", "<!channel> & <@U123> <https://evil.example|click>")], null, "hello <!here>");

        var json = JsonNode.Parse(ChatPayloadBuilder.Build(ChatProviderConstants.Slack, message))!;
        var text = json["blocks"]![1]!["text"]!["text"]!.GetValue<string>();
        var field = json["blocks"]![2]!["fields"]![0]!["text"]!.GetValue<string>();

        Assert.Equal("hello &lt;!here&gt;", text);
        Assert.Equal("*Job*\n&lt;!channel&gt; &amp; &lt;@U123&gt; &lt;https://evil.example|click&gt;", field);
        Assert.Equal("Automation - Job: &lt;!channel&gt; &amp; &lt;@U123&gt; &lt;https://evil.example|click&gt;", json["text"]!.GetValue<string>());
    }

    [Fact]
    public void Teams_FreeTextGetsItsOwnBlockBeforeTheFacts()
    {
        var message = new ChatMessage("HireHub automation", [new ChatField("Job", "Staff Engineer")], null, "Ready for review");

        var body = JsonNode.Parse(ChatPayloadBuilder.Build(ChatProviderConstants.Teams, message))!["attachments"]![0]!["content"]!["body"]!.AsArray();

        Assert.Equal(3, body.Count);
        Assert.Equal("Ready for review", body[1]!["text"]!.GetValue<string>());
        Assert.Equal("FactSet", body[2]!["type"]!.GetValue<string>());
    }

    [Fact]
    public void LongValuesAndTitles_AreCutAndNewlinesFlattened()
    {
        var message = new ChatMessage(new string('T', 400), [new ChatField("Job", new string('j', 1000) + "\nsecond line")]);

        var slack = JsonNode.Parse(ChatPayloadBuilder.Build(ChatProviderConstants.Slack, message))!;

        Assert.Equal(ChatPayloadBuilder.MaxTitleLength, slack["blocks"]![0]!["text"]!["text"]!.GetValue<string>().Length);
        Assert.DoesNotContain("\nsecond", slack["blocks"]![1]!["fields"]![0]!["text"]!.GetValue<string>());
        Assert.True(slack["blocks"]![1]!["fields"]![0]!["text"]!.GetValue<string>().Length < 320);
    }

    [Fact]
    public void AtMostEightFieldsAreSent()
    {
        var message = new ChatMessage("t", Enumerable.Range(0, 20).Select(i => new ChatField($"L{i}", "v")).ToList());

        var teams = JsonNode.Parse(ChatPayloadBuilder.Build(ChatProviderConstants.Teams, message))!;

        Assert.Equal(ChatPayloadBuilder.MaxFields, teams["attachments"]![0]!["content"]!["body"]![1]!["facts"]!.AsArray().Count);
    }
}
