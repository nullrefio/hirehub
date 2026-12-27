using Nullref.Common.AwsFakes;
using Nullref.HireHub.DocumentStorage.Models;
using Nullref.HireHub.DocumentStorage.Services;
using Xunit;

namespace Nullref.HireHub.DocumentStorage.Tests;

/// <summary>DocumentStorageService against the Nullref S3 fake (the same fake FakeAws=true uses at runtime). Each tenant gets its own
/// service instance over one shared fake bucket, exactly as separate requests would.</summary>
public class DocumentStorageServiceTests : IDisposable
{
    private readonly S3ServiceFake _s3 = new($"hirehub-docstorage-test-{Guid.NewGuid():N}");
    private readonly Guid _tenant = Guid.NewGuid();

    public void Dispose() => _s3.Cleanup();

    private DocumentStorageService GetService(Guid? tenantId = null, string bucket = "test-bucket")
        => new(new TestServiceConfiguration(tenantId ?? _tenant), _s3, new DocumentStorageSettings { BucketName = bucket });

    private static DocumentUploadModel Upload(string fileName = "cv.pdf", string contentType = "application/pdf", params byte[] content)
        => new() { FileName = fileName, ContentType = contentType, Content = content.Length == 0 ? [1, 2, 3] : content };

    [Fact]
    public async Task Save_ThenGet_RoundTripsBytesContentTypeAndFileName()
    {
        var service = GetService();

        var saved = await service.Save(Upload("Zoë Müller résumé.pdf", "application/pdf", 9, 8, 7));
        var result = await service.Get(saved.DocumentId);

        Assert.NotNull(result);
        Assert.Equal(new byte[] { 9, 8, 7 }, result!.Bytes);
        Assert.Equal("application/pdf", result.Document.ContentType);
        Assert.Equal("Zoë Müller résumé.pdf", result.Document.FileName);
        Assert.Equal(saved.DocumentId, result.Document.DocumentId);
    }

    [Fact]
    public async Task Save_GeneratesADistinctIdForEachCall()
    {
        var service = GetService();

        var first = await service.Save(Upload());
        var second = await service.Save(Upload());

        Assert.NotEqual(first.DocumentId, second.DocumentId);
    }

    [Fact]
    public async Task Get_ReturnsNull_ForAnUnknownDocument()
    {
        Assert.Null(await GetService().Get(Guid.NewGuid()));
        Assert.Null(await GetService().GetInfo(Guid.NewGuid()));
    }

    [Fact]
    public async Task Exists_IsTrueOnlyForAStoredDocument()
    {
        var service = GetService();
        var saved = await service.Save(Upload());

        Assert.True(await service.Exists(saved.DocumentId));
        Assert.False(await service.Exists(Guid.NewGuid()));
    }

    [Fact]
    public async Task Get_DoesNotCrossTenants()
    {
        var saved = await GetService().Save(Upload());

        Assert.Null(await GetService(Guid.NewGuid()).Get(saved.DocumentId));
    }

    [Fact]
    public async Task Delete_RemovesTheDocument_AndIsIdempotent()
    {
        var service = GetService();
        var saved = await service.Save(Upload());

        await service.Delete(saved.DocumentId);
        await service.Delete(saved.DocumentId);

        Assert.Null(await service.Get(saved.DocumentId));
    }

    [Fact]
    public async Task List_ReturnsOnlyTheTenantsDocuments()
    {
        var service = GetService();
        var mine1 = await service.Save(Upload());
        var mine2 = await service.Save(Upload());
        await GetService(Guid.NewGuid()).Save(Upload());

        var ids = await service.List();

        Assert.Equal(new[] { mine1.DocumentId, mine2.DocumentId }.OrderBy(x => x), ids.OrderBy(x => x));
    }

    [Fact]
    public async Task DeleteAll_RemovesEveryDocumentOfTheTenantAndNoOthers()
    {
        var service = GetService();
        var otherTenant = Guid.NewGuid();
        await service.Save(Upload());
        await service.Save(Upload());
        var others = await GetService(otherTenant).Save(Upload());

        var removed = await service.DeleteAll();

        Assert.Equal(2, removed);
        Assert.Empty(await service.List());
        Assert.NotNull(await GetService(otherTenant).Get(others.DocumentId));
    }

    [Fact]
    public async Task Save_WithoutABucket_FailsWithAClearError()
    {
        var service = GetService(bucket: "");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => service.Save(Upload()));

        Assert.Contains("BucketName", ex.Message);
    }
}
