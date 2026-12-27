namespace Nullref.HireHub.DocumentStorage.Models;

/// <summary>A file to store. FileName is the client's original name, kept only as metadata; it never becomes part of the storage key.</summary>
public class DocumentUploadModel : AbstractValidatableModel, IModel
{
    [Required]
    public string FileName { get; set; } = string.Empty;

    [Required]
    public string ContentType { get; set; } = string.Empty;

    [Required]
    public byte[] Content { get; set; } = [];
}

/// <summary>What is known about a stored document without downloading it. The tenant is always the caller's own.</summary>
public class StoredDocumentModel : AbstractValidatableModel, IModel
{
    public Guid DocumentId { get; set; }

    public string FileName { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public DateTime CreatedUtc { get; set; }
}

/// <summary>A stored document together with its bytes.</summary>
public class DocumentContentModel : AbstractValidatableModel, IModel
{
    public StoredDocumentModel Document { get; set; } = null!;

    public byte[] Bytes { get; set; } = [];
}
