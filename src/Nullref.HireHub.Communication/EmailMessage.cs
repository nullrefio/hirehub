namespace Nullref.HireHub.Communication;

/// <summary>An outbound email. At least one <see cref="To"/> recipient and one of
/// <see cref="HtmlBody"/>/<see cref="TextBody"/> are required.</summary>
public class EmailMessage
{
    public required IReadOnlyList<string> To { get; init; }

    public IReadOnlyList<string> Cc { get; init; } = [];

    public IReadOnlyList<string> Bcc { get; init; } = [];

    public IReadOnlyList<string> ReplyTo { get; init; } = [];

    public required string Subject { get; init; }

    public string? HtmlBody { get; init; }

    public string? TextBody { get; init; }
}

/// <param name="MessageId">The SES message id.</param>
/// <param name="DeliveredTo">The To addresses the email was actually sent to (the debug address
/// when redirected).</param>
/// <param name="WasRedirected">True when <see cref="EmailSettings.DebugRedirectEmail"/> replaced
/// the real recipients.</param>
public record EmailSendResult(string MessageId, IReadOnlyList<string> DeliveredTo, bool WasRedirected);
