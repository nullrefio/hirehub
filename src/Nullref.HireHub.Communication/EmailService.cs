using System.Net;
using System.Net.Mail;
using Amazon.SimpleEmailV2;
using Amazon.SimpleEmailV2.Model;
using Microsoft.Extensions.Logging;
using Nullref.Common.ModelBases;
using Nullref.HireHub.Services.Models;

namespace Nullref.HireHub.Communication;

/// <summary>
/// The one way HireHub services send email. Inject this into any ServiceBase-derived service
/// rather than talking to AWS SES directly.
/// </summary>
public interface IEmailService
{
    /// <summary>Sends <paramref name="message"/> through AWS SES (honouring
    /// <see cref="EmailSettings.DebugRedirectEmail"/>).</summary>
    Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

/// <summary>
/// AWS SES (v2 API) implementation of <see cref="IEmailService"/>.
///
/// Debug redirect: when <see cref="EmailSettings.DebugRedirectEmail"/> is non-empty, every email
/// goes to that address only (To/Cc/Bcc replaced) — for running locally against non-production
/// setups. In production the setting is blank and mail goes to the real recipients.
/// </summary>
[ScopedLifetime]
public class EmailService : ServiceBase, IEmailService
{
    private readonly IAmazonSimpleEmailServiceV2 _ses;
    private readonly EmailSettings _settings;
    private readonly ILogger _logger;

    public EmailService(
        IServiceConfiguration serviceConfiguration,
        IAmazonSimpleEmailServiceV2 ses,
        EmailSettings settings)
        : base(serviceConfiguration)
    {
        _ses = ses.ThrowIfArgumentNull();
        _settings = settings.ThrowIfArgumentNull();
        _logger = serviceConfiguration.LoggerFactory.CreateLogger<EmailService>();
    }

    public async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        message.ThrowIfArgumentNull();

        if (string.IsNullOrWhiteSpace(_settings.FromAddress))
            throw new InvalidOperationException("Missing Email:FromAddress configuration.");

        if (message.To.Count == 0)
            throw new ArgumentException("At least one To recipient is required.", nameof(message));

        if (string.IsNullOrWhiteSpace(message.HtmlBody) && string.IsNullOrWhiteSpace(message.TextBody))
            throw new ArgumentException("An HtmlBody or TextBody is required.", nameof(message));

        foreach (var address in message.To.Concat(message.Cc).Concat(message.Bcc).Concat(message.ReplyTo))
            EnsureValidAddress(address);

        var debugAddress = _settings.DebugRedirectEmail?.Trim();
        var redirected = !string.IsNullOrEmpty(debugAddress);

        List<string> to, cc, bcc;
        var subject = message.Subject;
        var html = message.HtmlBody;
        var text = message.TextBody;

        if (redirected)
        {
            EnsureValidAddress(debugAddress!);
            to = [debugAddress!];
            cc = [];
            bcc = [];

            var original = DescribeOriginalRecipients(message);
            subject = $"[DEBUG redirect] {message.Subject}";
            if (html is not null)
                html = $"<div style=\"padding:8px;margin-bottom:12px;background:#fff3cd;border:1px solid #ffe69c;font-family:sans-serif;font-size:13px\">DEBUG REDIRECT: this email was originally addressed to {WebUtility.HtmlEncode(original)}.</div>{html}";
            if (text is not null)
                text = $"[DEBUG REDIRECT: originally addressed to {original}]\n\n{text}";
        }
        else
        {
            to = [.. message.To];
            cc = [.. message.Cc];
            bcc = [.. message.Bcc];
        }

        var body = new Body();
        if (!string.IsNullOrWhiteSpace(html))
            body.Html = new Content { Data = html, Charset = "UTF-8" };
        if (!string.IsNullOrWhiteSpace(text))
            body.Text = new Content { Data = text, Charset = "UTF-8" };

        var request = new SendEmailRequest
        {
            FromEmailAddress = BuildFromAddress(),
            Destination = new Destination { ToAddresses = to, CcAddresses = cc, BccAddresses = bcc },
            ReplyToAddresses = [.. message.ReplyTo],
            Content = new EmailContent
            {
                Simple = new Message
                {
                    Subject = new Content { Data = subject, Charset = "UTF-8" },
                    Body = body,
                },
            },
        };

        if (!string.IsNullOrWhiteSpace(_settings.ConfigurationSetName))
            request.ConfigurationSetName = _settings.ConfigurationSetName;

        var response = await _ses.SendEmailAsync(request, cancellationToken);

        _logger.LogInformation(
            "Sent email {MessageId} to {Recipients}{Redirect}.",
            response.MessageId,
            string.Join(", ", to),
            redirected ? " (DebugRedirectEmail override active)" : string.Empty);

        return new EmailSendResult(response.MessageId, to, redirected);
    }

    private string BuildFromAddress()
        => string.IsNullOrWhiteSpace(_settings.FromDisplayName)
            ? _settings.FromAddress
            : new MailAddress(_settings.FromAddress, _settings.FromDisplayName).ToString();

    private static string DescribeOriginalRecipients(EmailMessage message)
    {
        var parts = new List<string> { $"To: {string.Join(", ", message.To)}" };
        if (message.Cc.Count > 0)
            parts.Add($"Cc: {string.Join(", ", message.Cc)}");
        if (message.Bcc.Count > 0)
            parts.Add($"Bcc: {string.Join(", ", message.Bcc)}");
        return string.Join("; ", parts);
    }

    private static void EnsureValidAddress(string address)
    {
        if (!MailAddress.TryCreate(address, out _))
            throw new ArgumentException($"'{address}' is not a valid email address.");
    }
}
