using Nullref.HireHub.DocumentStorage.Models;
using Nullref.HireHub.DocumentStorage.Services;

namespace Nullref.HireHub.Services.Core.Features.Application.Services;

public interface IResumeStorageService
{
    /// <summary>Stores fileBytes under a fresh, server-generated Guid — never a client-supplied name — and
    /// returns that Guid ("N" format) as a string, the opaque storage key Candidate.ResumeUrl stores.
    /// contentType is recorded alongside for Read to hand back.</summary>
    [CommandMethod]
    Task<string> Store(byte[] fileBytes, string contentType);

    /// <summary>Returns null for an unknown or malformed key, rather than throwing — CandidateController's
    /// GetResume action has its own not-found handling.</summary>
    [QueryMethod]
    Task<(byte[] Bytes, string ContentType)?> Read(string storageKey);
}

/// <summary>
/// Resume storage on top of <see cref="IDocumentStorageService"/> (Nullref.HireHub.DocumentStorage), the one layer that
/// talks to S3 — real or the Nullref fake, per the "FakeAws" switch. Resumes are documents in the caller's tenant
/// (DocumentStorageService reads IUserContextService.TenantId, which the public-application and integration flows also
/// populate), so one tenant can never read another's. Content-type/size validation happens at the controller before this is called.
/// The returned key is the document id in "N" format, the same shape the old local-disk store produced, so the
/// Candidate.ResumeUrl column is unchanged (resumes written by the old disk store are not migrated).
/// </summary>
[ScopedLifetime]
public class DocumentResumeStorageService(IDocumentStorageService documents) : IResumeStorageService
{
    private const string ResumeFileName = "resume";

    public async Task<string> Store(byte[] fileBytes, string contentType)
    {
        var stored = await documents.Save(new DocumentUploadModel
        {
            FileName = ResumeFileName,
            ContentType = contentType,
            Content = fileBytes,
        });

        return stored.DocumentId.ToString("N");
    }

    public async Task<(byte[] Bytes, string ContentType)?> Read(string storageKey)
    {
        // Only a prior Store() ever produces a key; a malformed one is simply "not found".
        if (!Guid.TryParseExact(storageKey, "N", out var documentId))
            return null;

        var content = await documents.Get(documentId);
        return content is null ? null : (content.Bytes, content.Document.ContentType);
    }
}
