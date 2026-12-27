namespace Nullref.HireHub.Services.Core.Features.Chat.Utilities;

/// <summary>
/// The only place that decides which webhook addresses HireHub will ever post to (Chunk 50b). The address is typed in by an
/// administrator, and HireHub's server then calls it, so an unchecked address would let a tenant admin make the server call
/// arbitrary internal or external hosts (SSRF). The rules are therefore a strict allowlist, applied when a channel is saved
/// AND again just before every delivery:
/// <list type="bullet">
/// <item>https only, no user-info (<c>https://good@evil</c>), no backslashes, no whitespace or control characters, at most 2000 characters;</item>
/// <item>port 443 only (Teams Workflows addresses spell it out);</item>
/// <item>a plain ASCII DNS name (no IP literals, no trailing dot, no punycode tricks);</item>
/// <item>Slack: exactly <c>hooks.slack.com</c>; Teams: a sub-domain of <c>webhook.office.com</c> or <c>logic.azure.com</c>;</item>
/// <item>a path (the secret part) must be present.</item>
/// </list>
/// Error messages never repeat the address.
/// </summary>
public static class ChatWebhookUrlRules
{
    public const int MaxLength = 2000;
    public const string SlackHost = "hooks.slack.com";
    public static readonly string[] TeamsHostSuffixes = ["webhook.office.com", "logic.azure.com"];

    /// <summary>Null when the address is acceptable for the provider; otherwise a short reason that is safe to show to the user.</summary>
    public static string? Validate(ChatProviderConstants provider, string? url)
        => TryParse(provider, url, out _, out var error) ? null : error;

    /// <summary>True (and the parsed address) when <see cref="Validate"/> would return null.</summary>
    public static bool TryParse(ChatProviderConstants provider, string? url, out Uri uri, out string? error)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(url))
        {
            error = "The webhook address is required.";
            return false;
        }

        if (url.Length > MaxLength)
        {
            error = $"The webhook address must be at most {MaxLength} characters.";
            return false;
        }

        if (url.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c == '\\'))
        {
            error = "The webhook address contains characters that are not allowed.";
            return false;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed))
        {
            error = "The webhook address is not a valid web address.";
            return false;
        }

        if (parsed.Scheme != Uri.UriSchemeHttps)
        {
            error = "The webhook address must start with https://.";
            return false;
        }

        if (parsed.UserInfo.Length > 0)
        {
            error = "The webhook address must not contain a user name or password.";
            return false;
        }

        if (!parsed.IsDefaultPort)
        {
            error = "The webhook address must use the standard https port.";
            return false;
        }

        var host = parsed.Host;
        if (parsed.HostNameType != UriHostNameType.Dns || !IsPlainDnsName(host))
        {
            error = "The webhook address must use a normal host name.";
            return false;
        }

        if (!IsAllowedHost(provider, host))
        {
            error = provider == ChatProviderConstants.Slack
                ? "A Slack webhook address must be on hooks.slack.com."
                : "A Teams webhook address must be on webhook.office.com or logic.azure.com.";
            return false;
        }

        if (parsed.AbsolutePath.Length <= 1)
        {
            error = "The webhook address is incomplete.";
            return false;
        }

        uri = parsed;
        error = null;
        return true;
    }

    /// <summary>The last six characters of the address, the only part the API shows back.</summary>
    public static string Hint(string url)
        => url.Length <= TenantDataContext.Entity.ChatChannel.MaxLengthValues.WebhookUrlHint
            ? url
            : url[^TenantDataContext.Entity.ChatChannel.MaxLengthValues.WebhookUrlHint..];

    private static bool IsAllowedHost(ChatProviderConstants provider, string host)
        => provider switch
        {
            ChatProviderConstants.Slack => host == SlackHost,
            ChatProviderConstants.Teams => TeamsHostSuffixes.Any(suffix => host.Length > suffix.Length + 1 && host.EndsWith("." + suffix, StringComparison.Ordinal)),
            _ => false,
        };

    /// <summary>Lower-case letters, digits, hyphens and dots only, no empty labels, no leading or trailing dot or hyphen per label.</summary>
    private static bool IsPlainDnsName(string host)
    {
        if (host.Length == 0 || host.Length > 253) return false;
        foreach (var label in host.Split('.'))
        {
            if (label.Length is 0 or > 63) return false;
            if (label[0] == '-' || label[^1] == '-') return false;
            if (!label.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-')) return false;
        }
        return true;
    }
}
