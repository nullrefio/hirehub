using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.IntegrationClient.Services;

/// <summary>Chunk 46b - the tenant-schema lookup behind IntegrationClientMiddleware: only ACTIVE clients resolve, and only
/// those are cached.</summary>
public class IntegrationClientResolverTests : TestBase
{
    private readonly IntegrationClientCache _cache = new();

    private IntegrationClientResolver BuildResolver() => GetService<IntegrationClientResolver>(_cache);

    private void SetActive(Guid id, bool active)
    {
        using var context = OpenTenantContext();
        context.IntegrationClient.Single(x => x.Id == id).IsActive = active;
        context.SaveChanges();
    }

    [Fact]
    public async Task ResolveActive_ActiveClient_ReturnsItsSnapshot_AndCachesIt()
    {
        var pipeline = OpenTenantContext().Pipeline.First().Id;
        var recruiter = Guid.NewGuid();
        var id = SeedIntegrationClient("board-a", "Board A", defaultPipelineId: pipeline, defaultRecruiterUserId: recruiter);

        var snapshot = await BuildResolver().ResolveActive(id);

        Assert.NotNull(snapshot);
        Assert.Equal(id, snapshot.Id);
        Assert.Equal("Board A", snapshot.Name);
        Assert.Equal("board-a", snapshot.Slug);
        Assert.Equal("Board A", snapshot.SourceLabel);
        Assert.Equal(pipeline, snapshot.DefaultPipelineId);
        Assert.Equal(recruiter, snapshot.DefaultRecruiterUserId);
        Assert.True(_cache.TryGet(TenantId, id, out _));
    }

    [Fact]
    public async Task ResolveActive_SecondCall_IsServedFromTheCache_EvenAfterTheRowIsRenamed()
    {
        var id = SeedIntegrationClient();
        await BuildResolver().ResolveActive(id);
        using (var context = OpenTenantContext())
        {
            context.IntegrationClient.Single(x => x.Id == id).Name = "Renamed behind the cache";
            context.SaveChanges();
        }

        Assert.Equal("Board A", (await BuildResolver().ResolveActive(id))!.Name);

        _cache.Remove(TenantId, id);
        Assert.Equal("Renamed behind the cache", (await BuildResolver().ResolveActive(id))!.Name);
    }

    [Fact]
    public async Task ResolveActive_InactiveClient_IsNull_AndNotCached()
    {
        var id = SeedIntegrationClient(isActive: false);

        Assert.Null(await BuildResolver().ResolveActive(id));
        Assert.False(_cache.TryGet(TenantId, id, out _));

        // Because nothing negative is cached, reactivating takes effect on the very next lookup.
        SetActive(id, true);
        Assert.NotNull(await BuildResolver().ResolveActive(id));
    }

    [Fact]
    public async Task ResolveActive_MissingClientOrEmptyId_IsNull()
    {
        Assert.Null(await BuildResolver().ResolveActive(Guid.NewGuid()));
        Assert.Null(await BuildResolver().ResolveActive(Guid.Empty));
        Assert.Equal(0, _cache.Count);
    }
}
