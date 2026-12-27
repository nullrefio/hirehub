using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;
using Nullref.HireHub.DocumentStorage.Models;
using Nullref.HireHub.DocumentStorage.Utilities;

namespace Nullref.HireHub.DocumentStorage.Services;

/// <summary>
/// The only way HireHub code creates, reads or deletes stored documents. Everything above this layer is S3-agnostic;
/// whether the bytes land in real S3 or the Nullref fake is decided once, at startup, by the "FakeAws" config switch
/// (see <see cref="DocumentStorageInstaller"/>). Documents belong to the CALLER's tenant
/// (<c>UserContextService.TenantId</c>, never a parameter, same hard rule as every other ServiceBase service), so one tenant
/// can never address another's documents. S3 key: "{tenantId}/{documentId}".
/// </summary>
public interface IDocumentStorageService
{
    /// <summary>Stores a new document under a server-generated id and returns its info.</summary>
    Task<StoredDocumentModel> Save(DocumentUploadModel upload, CancellationToken cancellationToken = default);

    /// <summary>Metadata only, or null if the document does not exist (for this tenant).</summary>
    Task<StoredDocumentModel?> GetInfo(Guid documentId, CancellationToken cancellationToken = default);

    /// <summary>Metadata and bytes, or null if the document does not exist (for this tenant).</summary>
    Task<DocumentContentModel?> Get(Guid documentId, CancellationToken cancellationToken = default);

    Task<bool> Exists(Guid documentId, CancellationToken cancellationToken = default);

    /// <summary>Ids of every document the tenant has.</summary>
    Task<IReadOnlyList<Guid>> List(CancellationToken cancellationToken = default);

    /// <summary>Deletes one document. A document that is already gone is not an error.</summary>
    Task Delete(Guid documentId, CancellationToken cancellationToken = default);

    /// <summary>Deletes every document the tenant has and returns how many were removed.</summary>
    Task<int> DeleteAll(CancellationToken cancellationToken = default);
}

[ScopedLifetime]
public class DocumentStorageService : ServiceBase, IDocumentStorageService
{
    private readonly IAmazonS3 _s3;
    private readonly DocumentStorageSettings _settings;

    public DocumentStorageService(IServiceConfiguration serviceConfiguration, IAmazonS3 s3, DocumentStorageSettings settings)
        : base(serviceConfiguration)
    {
        _s3 = s3.ThrowIfArgumentNull();
        _settings = settings.ThrowIfArgumentNull();
    }

    private Guid TenantId => UserContextService.TenantId;

    private string Bucket => !string.IsNullOrWhiteSpace(_settings.BucketName)
        ? _settings.BucketName
        : throw new InvalidOperationException($"Missing {DocumentStorageSettings.SectionName}:{nameof(DocumentStorageSettings.BucketName)} configuration (or set FakeAws to true).");

    public async Task<StoredDocumentModel> Save(DocumentUploadModel upload, CancellationToken cancellationToken = default)
    {
        upload.ThrowIfArgumentNull();

        var documentId = Guid.NewGuid();
        var createdUtc = DateTime.UtcNow;

        var request = new PutObjectRequest
        {
            BucketName = Bucket,
            Key = DocumentKeys.Build(TenantId, documentId),
            InputStream = new MemoryStream(upload.Content),
            ContentType = upload.ContentType,
            ServerSideEncryptionMethod = ServerSideEncryptionMethod.AES256,
        };
        request.Metadata.WriteDocumentMetadata(upload, createdUtc);

        await _s3.PutObjectAsync(request, cancellationToken);

        return new StoredDocumentModel
        {
            DocumentId = documentId,
            FileName = upload.FileName,
            ContentType = upload.ContentType,
            SizeBytes = upload.Content.LongLength,
            CreatedUtc = createdUtc,
        };
    }

    public async Task<StoredDocumentModel?> GetInfo(Guid documentId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _s3.GetObjectMetadataAsync(Bucket, DocumentKeys.Build(TenantId, documentId), cancellationToken);
            // The fake reports the metadata file's length rather than the object's, so the size here is exact on real S3 only.
            return response.Metadata.ToModel(documentId, response.ContentLength);
        }
        catch (AmazonS3Exception ex) when (ex.IsNotFound())
        {
            return null;
        }
    }

    public async Task<DocumentContentModel?> Get(Guid documentId, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _s3.GetObjectAsync(Bucket, DocumentKeys.Build(TenantId, documentId), cancellationToken);
            using var buffer = new MemoryStream();
            await response.ResponseStream.CopyToAsync(buffer, cancellationToken);
            var bytes = buffer.ToArray();

            return new DocumentContentModel
            {
                Document = response.Metadata.ToModel(documentId, bytes.LongLength),
                Bytes = bytes,
            };
        }
        catch (AmazonS3Exception ex) when (ex.IsNotFound())
        {
            return null;
        }
    }

    public async Task<bool> Exists(Guid documentId, CancellationToken cancellationToken = default)
        => await GetInfo(documentId, cancellationToken) is not null;

    public async Task<IReadOnlyList<Guid>> List(CancellationToken cancellationToken = default)
    {
        var tenantId = TenantId;
        var ids = new List<Guid>();
        var request = new ListObjectsV2Request { BucketName = Bucket, Prefix = $"{DocumentKeys.TenantPrefix(tenantId)}/" };

        ListObjectsV2Response response;
        do
        {
            response = await _s3.ListObjectsV2Async(request, cancellationToken);
            foreach (var s3Object in response.S3Objects ?? [])
            {
                if (DocumentKeys.TryParseDocumentId(tenantId, s3Object.Key, out var id))
                    ids.Add(id);
            }

            request.ContinuationToken = response.NextContinuationToken;
        }
        while (response.IsTruncated == true);

        return ids;
    }

    public async Task Delete(Guid documentId, CancellationToken cancellationToken = default)
    {
        try
        {
            await _s3.DeleteObjectAsync(Bucket, DocumentKeys.Build(TenantId, documentId), cancellationToken);
        }
        catch (AmazonS3Exception ex) when (ex.IsNotFound())
        {
            // Real S3 deletes are idempotent; the fake throws for a missing key. Either way: already gone is fine.
        }
    }

    public async Task<int> DeleteAll(CancellationToken cancellationToken = default)
    {
        var ids = await List(cancellationToken);
        foreach (var id in ids)
            await Delete(id, cancellationToken);

        _logger.LogInformation("Deleted {Count} stored documents for tenant {TenantId}", ids.Count, TenantId);
        return ids.Count;
    }
}
