using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Nullref.HireHub.Services.Core.Features.Email.Services;

public interface IEmailSender
{
    Task Send(string toEmail, string subject, string body);
}

/// <summary>
/// A STATED PLACEHOLDER (TIER0-CHUNK9-SPEC.md §0 Decision 8) — explicitly not production email
/// infrastructure. No SMTP relay, no third-party email API account, and no sending
/// domain/DKIM setup exist anywhere for HireHub; provisioning one is an infrastructure/vendor
/// decision this spec has no authority to make unilaterally, the same category of deferral
/// TIER0-CHUNK7-SPEC.md applied to resume storage (LocalDiskResumeStorageService). Writes the
/// fully rendered email to a single configured local directory ("EmailOutboxPath") as a plain
/// "{guid}.txt" file (headers then body) and logs at Information. Swapping in a real SMTP/API-
/// based sender later only touches this one implementation, never IEmailSender's shape or any of
/// its callers.
///
/// Unlike IResumeParsingService.Parse's best-effort SDK-failure case, a failed send here is a
/// real operational problem worth surfacing — no try/catch swallowing.
/// </summary>
// Not auto-registered: EmailSenderInstaller (RestApi) picks this or SesEmailSender based on Email:FromAddress.
public class LoggingEmailSender : IEmailSender
{
    private readonly string _outboxPath;
    private readonly ILogger<LoggingEmailSender> _logger;

    public LoggingEmailSender(IConfiguration configuration, ILogger<LoggingEmailSender> logger)
    {
        _logger = logger;

        // Fails fast, same "?? throw" shape LocalDiskResumeStorageService already established
        // for "ResumeStoragePath" (TIER0-CHUNK7-SPEC.md §9) — mirrored exactly for
        // "EmailOutboxPath" per this chunk's own §0 Decision 8/§9.
        _outboxPath = configuration["EmailOutboxPath"] is { Length: > 0 } path
            ? path
            : throw new InvalidOperationException("Missing EmailOutboxPath configuration.");

        Directory.CreateDirectory(_outboxPath);
    }

    public async Task Send(string toEmail, string subject, string body)
    {
        var fileName = $"{Guid.NewGuid()}.txt";
        var content = $"To: {toEmail}\nSubject: {subject}\n\n{body}";

        await File.WriteAllTextAsync(Path.Combine(_outboxPath, fileName), content);

        _logger.LogInformation("Logged outbound email to {ToEmail} as {FileName} (EmailOutboxPath placeholder sender, no real delivery).", toEmail, fileName);
    }
}
