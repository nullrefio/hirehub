using System.Globalization;
using System.Net;
using System.Text;
using Amazon.S3;
using Amazon.S3.Model;
using Nullref.HireHub.DocumentStorage.Models;

namespace Nullref.HireHub.DocumentStorage.Utilities;

internal static class Extensions
{
    // S3 user metadata must be ASCII, so the original file name travels hex-encoded (same approach as the reference project).
    private const string FileNameKey = "file-name-hex";
    private const string ContentTypeKey = "media-type";
    private const string CreatedKey = "create-date";

    /// <summary>Real S3 reports a missing key as 404 / NoSuchKey; the Nullref fake throws a bare "does not exist" message.</summary>
    public static bool IsNotFound(this AmazonS3Exception ex)
        => ex.StatusCode == HttpStatusCode.NotFound
           || ex.ErrorCode is "NoSuchKey" or "NotFound"
           || ex.Message.Contains("does not exist", StringComparison.OrdinalIgnoreCase);

    public static void WriteDocumentMetadata(this MetadataCollection metadata, DocumentUploadModel upload, DateTime createdUtc)
    {
        metadata[FileNameKey] = Convert.ToHexString(Encoding.UTF8.GetBytes(upload.FileName));
        metadata[ContentTypeKey] = upload.ContentType;
        metadata[CreatedKey] = createdUtc.ToString("O", CultureInfo.InvariantCulture);
    }

    public static StoredDocumentModel ToModel(this MetadataCollection metadata, Guid documentId, long sizeBytes)
    {
        var fileNameHex = metadata[FileNameKey];
        var contentType = metadata[ContentTypeKey];

        return new StoredDocumentModel
        {
            DocumentId = documentId,
            FileName = string.IsNullOrEmpty(fileNameHex) ? string.Empty : Encoding.UTF8.GetString(Convert.FromHexString(fileNameHex)),
            ContentType = string.IsNullOrEmpty(contentType) ? "application/octet-stream" : contentType,
            SizeBytes = sizeBytes,
            CreatedUtc = DateTime.TryParse(metadata[CreatedKey], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var created) ? created : default,
        };
    }
}
