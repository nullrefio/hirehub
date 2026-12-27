using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nullref.HireHub.Communication;
using Nullref.HireHub.Services.Core.Features.Email.Services;

namespace Nullref.HireHub.Hosting.Email;

/// <summary>
/// Chooses the <see cref="IEmailSender"/> implementation: the real AWS SES sender when
/// Email:FromAddress is configured, otherwise the LoggingEmailSender outbox-file placeholder
/// (tests, the seeder and any unconfigured environment keep the old behaviour). This is the body of
/// the former RestApi <c>EmailSenderInstaller</c>, moved here in Chunk 46a as a plain extension
/// method (not an IServiceInstaller, see DataContextRegistration).
/// </summary>
public static class EmailSenderRegistration
{
    public static IServiceCollection AddHireHubEmailSender(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection(EmailSettings.SectionName).Get<EmailSettings>() ?? new EmailSettings();

        if (!string.IsNullOrWhiteSpace(settings.FromAddress))
            services.AddScoped<IEmailSender, SesEmailSender>();
        else
            services.AddScoped<IEmailSender, LoggingEmailSender>();

        return services;
    }
}
