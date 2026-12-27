using Nullref.HireHub.Hosting.DistributedLock;
using Nullref.HireHub.Services.Core.Features.DistributedLock.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.DistributedLock;

/// <summary>The in-memory lock honours the same contract the Postgres one does (a held name cannot be taken twice, releasing frees it). The Postgres lock itself needs a real server and is not run here; only its key derivation is.</summary>
public class DistributedLockServiceTests
{
    [Fact]
    public async Task TryAcquire_ASecondAcquireOfAHeldName_Fails()
    {
        var locks = new InMemoryDistributedLockService();

        await using var first = await locks.TryAcquire("weekly-digest:a");
        var second = await locks.TryAcquire("weekly-digest:a");

        Assert.NotNull(first);
        Assert.Null(second);
    }

    [Fact]
    public async Task TryAcquire_DisposingTheLease_AllowsAReacquire()
    {
        var locks = new InMemoryDistributedLockService();

        var first = await locks.TryAcquire("weekly-digest:a");
        Assert.NotNull(first);
        await first.DisposeAsync();

        await using var again = await locks.TryAcquire("weekly-digest:a");
        Assert.NotNull(again);
    }

    [Fact]
    public async Task TryAcquire_DifferentNamesDoNotBlockEachOther()
    {
        var locks = new InMemoryDistributedLockService();

        await using var a = await locks.TryAcquire("weekly-digest:a");
        await using var b = await locks.TryAcquire("weekly-digest:b");

        Assert.NotNull(a);
        Assert.NotNull(b);
    }

    [Fact]
    public async Task Dispose_ATwiceDisposedStaleLease_DoesNotReleaseANewHolder()
    {
        var locks = new InMemoryDistributedLockService();

        var first = await locks.TryAcquire("k");
        await first!.DisposeAsync();
        await using var second = await locks.TryAcquire("k");
        await first.DisposeAsync();

        Assert.Null(await locks.TryAcquire("k"));
    }

    [Fact]
    public void KeyFor_IsStablePerName_AndDiffersBetweenNames()
    {
        var a = PostgresDistributedLockService.KeyFor("weekly-digest:11111111-1111-1111-1111-111111111111");

        Assert.Equal(a, PostgresDistributedLockService.KeyFor("weekly-digest:11111111-1111-1111-1111-111111111111"));
        Assert.NotEqual(a, PostgresDistributedLockService.KeyFor("weekly-digest:22222222-2222-2222-2222-222222222222"));
    }
}
