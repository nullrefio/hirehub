using System.Reflection;
using Amazon;
using Amazon.Runtime;
using Amazon.SimpleEmailV2;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Nullref.HireHub.Communication;

/// <summary>
/// Registers <see cref="EmailSettings"/> (the "Email" config section) and the AWS SES client.
/// AWS credentials come from the SDK's default chain (env vars, shared profile, IAM role);
/// local dev may set Email:AwsAccessKeyId/AwsSecretAccessKey in the gitignored
/// appsettings.development.json instead. The client is created lazily on first use, so hosts that never send email
/// (tests, the migration runner) need no AWS configuration.
/// </summary>
public class CommunicationInstaller : ServiceInstallerBase
{
    public override void InstallServices(IServiceCollection services, IConfiguration configuration, Dictionary<string, string> bag, params Assembly[] assemblies)
    {
        var settings = configuration.GetSection(EmailSettings.SectionName).Get<EmailSettings>() ?? new EmailSettings();
        services.AddSingleton(settings);

        services.AddSingleton<IAmazonSimpleEmailServiceV2>(_ =>
        {
            var region = string.IsNullOrWhiteSpace(settings.AwsRegion)
                ? null
                : RegionEndpoint.GetBySystemName(settings.AwsRegion);

            // Explicit keys (local dev only) win over the SDK's default credential chain.
            if (!string.IsNullOrWhiteSpace(settings.AwsAccessKeyId) && !string.IsNullOrWhiteSpace(settings.AwsSecretAccessKey))
            {
                var credentials = new BasicAWSCredentials(settings.AwsAccessKeyId, settings.AwsSecretAccessKey);
                return region is null
                    ? new AmazonSimpleEmailServiceV2Client(credentials)
                    : new AmazonSimpleEmailServiceV2Client(credentials, region);
            }

            return region is null
                ? new AmazonSimpleEmailServiceV2Client()
                : new AmazonSimpleEmailServiceV2Client(region);
        });
    }
}
