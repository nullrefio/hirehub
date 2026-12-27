using System.Reflection;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nullref.Common.AwsFakes;
using Nullref.HireHub.DocumentStorage.Models;
using Nullref.HireHub.DocumentStorage.Services;
using Nullref.HireHub.Infrastructure;

namespace Nullref.HireHub.DocumentStorage;

/// <summary>
/// Registers <see cref="IDocumentStorageService"/> and the S3 client behind it. The top-level
/// "FakeAws" config key (true/false, exactly as in the reference projects) decides, once at startup,
/// whether IAmazonS3 is the Nullref <see cref="S3ServiceFake"/> (files under the OS temp folder, no AWS
/// needed) or a real AWS client. The real client is created lazily on first use, so hosts that never
/// touch documents (tests, the migration runner) need no AWS configuration.
/// </summary>
public class DocumentStorageInstaller : ServiceInstallerBase
{
    public const string FakeAwsKey = "FakeAws";

    public override void InstallServices(IServiceCollection services, IConfiguration configuration, Dictionary<string, string> bag, params Assembly[] assemblies)
    {
        var settings = configuration.GetSection(DocumentStorageSettings.SectionName).Get<DocumentStorageSettings>() ?? new DocumentStorageSettings();
        var fakeAws = bool.TryParse(configuration[FakeAwsKey], out var fake) && fake;

        if (fakeAws)
        {
            if (string.IsNullOrWhiteSpace(settings.BucketName))
                settings.BucketName = DocumentStorageSettings.DefaultFakeBucket;
            if (string.IsNullOrWhiteSpace(settings.FakeFolder))
                settings.FakeFolder = DocumentStorageSettings.DefaultFakeFolder;

            services.AddSingleton<IAmazonS3>(new S3ServiceFake(settings.FakeFolder));
        }
        else
        {
            services.AddSingleton<IAmazonS3>(_ => CreateRealClient(settings));
        }

        // IDocumentStorageService itself ([ScopedLifetime], like every other service) is registered by the
        // attribute-driven scan of this assembly; only its S3 client and settings are wired here.
        services.AddSingleton(settings);
    }

    private static IAmazonS3 CreateRealClient(DocumentStorageSettings settings)
    {
        var region = string.IsNullOrWhiteSpace(settings.AwsRegion) ? null : RegionEndpoint.GetBySystemName(settings.AwsRegion);

        // Explicit keys (local dev only) win over the SDK's default credential chain.
        if (!string.IsNullOrWhiteSpace(settings.AwsAccessKeyId) && !string.IsNullOrWhiteSpace(settings.AwsSecretAccessKey))
        {
            var credentials = new BasicAWSCredentials(settings.AwsAccessKeyId, settings.AwsSecretAccessKey);
            return region is null ? new AmazonS3Client(credentials) : new AmazonS3Client(credentials, region);
        }

        return region is null ? new AmazonS3Client() : new AmazonS3Client(region);
    }
}
