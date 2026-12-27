using Nullref.HireHub.DocumentStorage.Models;
using Nullref.HireHub.DocumentStorage.Services;
using Nullref.HireHub.Services.Core.Features.Application.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.Application.Services;

/// <summary>The resume store is a thin adapter over IDocumentStorageService: it round-trips bytes and content type and returns
/// null for unknown or malformed keys. Tenant isolation and S3 behavior are tested in Nullref.HireHub.DocumentStorage.Tests.</summary>
public class DocumentResumeStorageServiceTests
{
    private static DocumentResumeStorageService GetService() => new(new InMemoryDocumentStorageService());

    [Fact]
    public async Task Store_ThenRead_RoundTripsBytesAndContentType()
    {
        var service = GetService();
        var bytes = new byte[] { 1, 2, 3, 4, 5 };

        var key = await service.Store(bytes, "application/pdf");
        var result = await service.Read(key);

        Assert.NotNull(result);
        Assert.Equal(bytes, result!.Value.Bytes);
        Assert.Equal("application/pdf", result.Value.ContentType);
    }

    [Fact]
    public async Task Store_GeneratesADistinctNFormatKey_ForEachCall()
    {
        var service = GetService();

        var key1 = await service.Store([1], "application/pdf");
        var key2 = await service.Store([2], "application/pdf");

        Assert.NotEqual(key1, key2);
        Assert.True(Guid.TryParseExact(key1, "N", out _));
    }

    [Fact]
    public async Task Read_ReturnsNull_ForAnUnknownKey()
        => Assert.Null(await GetService().Read(Guid.NewGuid().ToString("N")));

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("../../etc/passwd")]
    [InlineData("")]
    public async Task Read_ReturnsNull_ForAMalformedKey(string key)
        => Assert.Null(await GetService().Read(key));

    private class InMemoryDocumentStorageService : IDocumentStorageService
    {
        private readonly Dictionary<Guid, DocumentContentModel> _store = new();

        public Task<StoredDocumentModel> Save(DocumentUploadModel upload, CancellationToken cancellationToken = default)
        {
            var document = new StoredDocumentModel
            {
                DocumentId = Guid.NewGuid(),
                FileName = upload.FileName,
                ContentType = upload.ContentType,
                SizeBytes = upload.Content.Length,
            };
            _store[document.DocumentId] = new DocumentContentModel { Document = document, Bytes = upload.Content };
            return Task.FromResult(document);
        }

        public Task<DocumentContentModel?> Get(Guid documentId, CancellationToken cancellationToken = default)
            => Task.FromResult(_store.GetValueOrDefault(documentId));

        public Task<StoredDocumentModel?> GetInfo(Guid documentId, CancellationToken cancellationToken = default)
            => Task.FromResult(_store.GetValueOrDefault(documentId)?.Document);

        public Task<bool> Exists(Guid documentId, CancellationToken cancellationToken = default)
            => Task.FromResult(_store.ContainsKey(documentId));

        public Task<IReadOnlyList<Guid>> List(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Guid>>(_store.Keys.ToList());

        public Task Delete(Guid documentId, CancellationToken cancellationToken = default)
        {
            _store.Remove(documentId);
            return Task.CompletedTask;
        }

        public Task<int> DeleteAll(CancellationToken cancellationToken = default)
        {
            var count = _store.Count;
            _store.Clear();
            return Task.FromResult(count);
        }
    }
}
