using Nullref.HireHub.Communication;

namespace Nullref.HireHub.Services.Core.Features.Email.Services;

/// <summary>
/// Real <see cref="IEmailSender"/>: delivers through AWS SES via <see cref="IEmailService"/>
/// (which also applies Email:DebugRedirectEmail). Selected instead of <see cref="LoggingEmailSender"/>
/// when Email:FromAddress is configured (see RestApi EmailSenderInstaller). Bodies are plain text.
/// Failures propagate to the caller, same as LoggingEmailSender.
/// </summary>
public class SesEmailSender(IEmailService emailService) : IEmailSender
{
    public async Task Send(string toEmail, string subject, string body)
        => await emailService.SendAsync(new EmailMessage
        {
            To = [toEmail],
            Subject = subject,
            TextBody = body,
        });
}
