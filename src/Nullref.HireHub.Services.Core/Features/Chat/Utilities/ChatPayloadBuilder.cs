using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Nullref.HireHub.Services.Core.Features.Chat.Utilities;

/// <summary>One label/value line of a chat message ("Job" / "Staff Engineer").</summary>
public sealed record ChatField(string Label, string Value);

/// <summary>
/// What a chat post says, before it is shaped for Slack or Teams (Chunk 50b): a title, optional free text (an automation rule's
/// message), label/value fields and an optional link into HireHub. It is deliberately this small: whatever is not representable
/// here (compensation, scorecard content, notes, self-identification data) cannot end up in a chat post by accident.
/// </summary>
public sealed record ChatMessage(string Title, IReadOnlyList<ChatField> Fields, string? LinkUrl = null, string? Text = null)
{
    public const string LinkLabel = "Open in HireHub";
}

/// <summary>
/// Turns a <see cref="ChatMessage"/> into the JSON body each product expects. Slack: <c>{ text, blocks }</c> with the free text
/// escaped for mrkdwn (<c>&amp; &lt; &gt;</c>, so a job title cannot ping <c>&lt;!channel&gt;</c>). Teams (Workflows webhook):
/// <c>{ type: "message", attachments: [{ contentType: adaptive card, content: AdaptiveCard 1.4 }] }</c>. Lengths are capped
/// because both products reject oversized blocks. Output is compact JSON with a stable property order (golden-tested).
/// </summary>
public static class ChatPayloadBuilder
{
    public const int MaxTitleLength = 150;
    public const int MaxTextLength = 500;
    public const int MaxValueLength = 300;
    public const int MaxFields = 8;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Build(ChatProviderConstants provider, ChatMessage message)
        => (provider == ChatProviderConstants.Teams ? BuildTeams(message) : BuildSlack(message)).ToJsonString(Options);

    public static JsonObject BuildSlack(ChatMessage message)
    {
        var title = Cut(message.Title, MaxTitleLength);
        var fields = message.Fields.Take(MaxFields).ToList();

        // The fallback text is mrkdwn too (notifications and screen readers show it), so it is escaped like the blocks.
        var fallback = EscapeSlack(string.Join(" - ", new[] { title }.Concat(fields.Select(x => $"{x.Label}: {Cut(x.Value, MaxValueLength)}"))));

        var blocks = new JsonArray
        {
            new JsonObject
            {
                ["type"] = "header",
                ["text"] = new JsonObject { ["type"] = "plain_text", ["text"] = title },
            },
        };

        if (!string.IsNullOrWhiteSpace(message.Text))
        {
            blocks.Add(new JsonObject
            {
                ["type"] = "section",
                ["text"] = new JsonObject { ["type"] = "mrkdwn", ["text"] = EscapeSlack(Cut(message.Text, MaxTextLength)) },
            });
        }

        if (fields.Count > 0)
        {
            var slackFields = new JsonArray();
            foreach (var field in fields)
                slackFields.Add(new JsonObject { ["type"] = "mrkdwn", ["text"] = $"*{EscapeSlack(field.Label)}*\n{EscapeSlack(Cut(field.Value, MaxValueLength))}" });
            blocks.Add(new JsonObject { ["type"] = "section", ["fields"] = slackFields });
        }

        if (IsWebLink(message.LinkUrl))
        {
            blocks.Add(new JsonObject
            {
                ["type"] = "actions",
                ["elements"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["type"] = "button",
                        ["text"] = new JsonObject { ["type"] = "plain_text", ["text"] = ChatMessage.LinkLabel },
                        ["url"] = message.LinkUrl,
                    },
                },
            });
        }

        return new JsonObject { ["text"] = fallback, ["blocks"] = blocks };
    }

    public static JsonObject BuildTeams(ChatMessage message)
    {
        var body = new JsonArray
        {
            new JsonObject
            {
                ["type"] = "TextBlock",
                ["text"] = Cut(message.Title, MaxTitleLength),
                ["weight"] = "Bolder",
                ["size"] = "Medium",
                ["wrap"] = true,
            },
        };

        if (!string.IsNullOrWhiteSpace(message.Text))
            body.Add(new JsonObject { ["type"] = "TextBlock", ["text"] = Cut(message.Text, MaxTextLength), ["wrap"] = true });

        var fields = message.Fields.Take(MaxFields).ToList();
        if (fields.Count > 0)
        {
            var facts = new JsonArray();
            foreach (var field in fields)
                facts.Add(new JsonObject { ["title"] = field.Label, ["value"] = Cut(field.Value, MaxValueLength) });
            body.Add(new JsonObject { ["type"] = "FactSet", ["facts"] = facts });
        }

        var card = new JsonObject
        {
            ["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json",
            ["type"] = "AdaptiveCard",
            ["version"] = "1.4",
            ["body"] = body,
        };

        if (IsWebLink(message.LinkUrl))
        {
            card["actions"] = new JsonArray
            {
                new JsonObject { ["type"] = "Action.OpenUrl", ["title"] = ChatMessage.LinkLabel, ["url"] = message.LinkUrl },
            };
        }

        return new JsonObject
        {
            ["type"] = "message",
            ["attachments"] = new JsonArray
            {
                new JsonObject { ["contentType"] = "application/vnd.microsoft.card.adaptive", ["content"] = card },
            },
        };
    }

    /// <summary>Slack mrkdwn control characters: only &amp;, &lt; and &gt; are special, and escaping them stops <c>&lt;!channel&gt;</c>,
    /// <c>&lt;@U123&gt;</c> and link injection in text that comes from job titles or candidate names.</summary>
    public static string EscapeSlack(string value)
        => value.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);

    private static bool IsWebLink(string? url)
        => url != null && Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    private static string Cut(string value, int max)
    {
        var flat = value.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
        return flat.Length <= max ? flat : flat[..(max - 1)] + "…";
    }
}
