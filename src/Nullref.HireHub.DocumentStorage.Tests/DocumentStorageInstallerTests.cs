using Amazon.S3;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nullref.Common.AwsFakes;
using Nullref.HireHub.DocumentStorage.Models;
using Xunit;

namespace Nullref.HireHub.DocumentStorage.Tests;

/// <summary>The "FakeAws" switch: chosen once, at registration time, by dependency injection.</summary>
public class DocumentStorageInstallerTests
{
    private static ServiceProvider Build(Dictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        new DocumentStorageInstaller().InstallServices(services, configuration);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void FakeAwsTrue_RegistersTheNullrefS3Fake_AndDefaultsTheBucket()
    {
        using var provider = Build(new()
        {
            ["FakeAws"] = "true",
            ["DocumentStorage:FakeFolder"] = $"hirehub-installer-test-{Guid.NewGuid():N}",
        });

        Assert.IsType<S3ServiceFake>(provider.GetRequiredService<IAmazonS3>());
        Assert.Equal(DocumentStorageSettings.DefaultFakeBucket, provider.GetRequiredService<DocumentStorageSettings>().BucketName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    [InlineData("not-a-bool")]
    public void FakeAwsOffOrMissing_RegistersARealS3Client(string? fakeAws)
    {
        using var provider = Build(new()
        {
            ["FakeAws"] = fakeAws,
            ["DocumentStorage:BucketName"] = "real-bucket",
            ["DocumentStorage:AwsRegion"] = "us-east-1",
            ["DocumentStorage:AwsAccessKeyId"] = "test-key",
            ["DocumentStorage:AwsSecretAccessKey"] = "test-secret",
        });

        var s3 = provider.GetRequiredService<IAmazonS3>();

        Assert.IsType<AmazonS3Client>(s3);
        Assert.Equal("real-bucket", provider.GetRequiredService<DocumentStorageSettings>().BucketName);
    }
}
