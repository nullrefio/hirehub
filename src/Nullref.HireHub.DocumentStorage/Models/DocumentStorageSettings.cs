namespace Nullref.HireHub.DocumentStorage.Models;

/// <summary>
/// The "DocumentStorage" config section. The fake/real switch is NOT in here: it is the top-level
/// "FakeAws" key (same name and meaning as in the reference projects), read by
/// <see cref="DocumentStorageInstaller"/>.
/// </summary>
public class DocumentStorageSettings
{
    public const string SectionName = "DocumentStorage";

    public const string DefaultFakeFolder = "hirehub-fake-s3";

    public const string DefaultFakeBucket = "hirehub-documents-fake";

    /// <summary>S3 bucket all documents live in (real AWS). Required when FakeAws is off; defaulted when it is on.</summary>
    public string BucketName { get; set; } = string.Empty;

    /// <summary>AWS region system name (e.g. "us-east-1"). Empty = the SDK's default resolution (AWS_REGION, profile).</summary>
    public string AwsRegion { get; set; } = string.Empty;

    /// <summary>Local dev only: explicit keys that win over the SDK's default credential chain.</summary>
    public string AwsAccessKeyId { get; set; } = string.Empty;

    public string AwsSecretAccessKey { get; set; } = string.Empty;

    /// <summary>Folder name (under the OS temp directory) the fake S3 writes into when FakeAws is on.
    /// Host processes that should share fake documents (RestApi, IntegrationApi, MockData) use the same name.</summary>
    public string FakeFolder { get; set; } = DefaultFakeFolder;
}
