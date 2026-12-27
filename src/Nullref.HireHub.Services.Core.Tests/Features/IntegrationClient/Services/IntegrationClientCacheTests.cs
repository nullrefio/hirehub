using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.IntegrationClient.Services;

public class IntegrationClientCacheTests
{
    private static IntegrationClientSnapshot Snapshot(Guid? id = null) => new(id ?? Guid.NewGuid(), "Board", "board", "Board", null, null);

    [Fact]
    public void DefaultTimeToLive_IsOneMinute()
        => Assert.Equal(TimeSpan.FromMinutes(1), IntegrationClientCache.DefaultTimeToLive);

    [Fact]
    public void TryGet_AfterSet_ReturnsTheSnapshot()
    {
        var cache = new IntegrationClientCache();
        var tenant = Guid.NewGuid();
        var snapshot = Snapshot();

        cache.Set(tenant, snapshot);

        Assert.True(cache.TryGet(tenant, snapshot.Id, out var found));
        Assert.Same(snapshot, found);
    }

    [Fact]
    public void TryGet_UnknownKey_IsAMiss()
        => Assert.False(new IntegrationClientCache().TryGet(Guid.NewGuid(), Guid.NewGuid(), out _));

    [Fact]
    public void Entries_AreKeyedByTenantAndClient_SoTheSameClientIdOfAnotherTenantIsAMiss()
    {
        var cache = new IntegrationClientCache();
        var snapshot = Snapshot();
        cache.Set(Guid.NewGuid(), snapshot);

        Assert.False(cache.TryGet(Guid.NewGuid(), snapshot.Id, out _));
    }

    [Fact]
    public async Task TryGet_AfterTheTimeToLive_IsAMiss_AndDropsTheEntry()
    {
        var cache = new IntegrationClientCache(TimeSpan.FromMilliseconds(40));
        var tenant = Guid.NewGuid();
        var snapshot = Snapshot();
        cache.Set(tenant, snapshot);
        Assert.True(cache.TryGet(tenant, snapshot.Id, out _));

        await Task.Delay(120);

        Assert.False(cache.TryGet(tenant, snapshot.Id, out _));
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public async Task TheTimeToLive_IsAbsolute_NotSliding()
    {
        var cache = new IntegrationClientCache(TimeSpan.FromMilliseconds(150));
        var tenant = Guid.NewGuid();
        var snapshot = Snapshot();
        cache.Set(tenant, snapshot);

        for (var i = 0; i < 4; i++)
        {
            await Task.Delay(50);
            cache.TryGet(tenant, snapshot.Id, out _); // reading must not extend the lifetime
        }

        Assert.False(cache.TryGet(tenant, snapshot.Id, out _));
    }

    [Fact]
    public void Remove_EvictsOnlyThatEntry()
    {
        var cache = new IntegrationClientCache();
        var tenant = Guid.NewGuid();
        var a = Snapshot();
        var b = Snapshot();
        cache.Set(tenant, a);
        cache.Set(tenant, b);

        cache.Remove(tenant, a.Id);

        Assert.False(cache.TryGet(tenant, a.Id, out _));
        Assert.True(cache.TryGet(tenant, b.Id, out _));
    }

    [Fact]
    public void Remove_OfAnUnknownEntry_IsHarmless()
        => new IntegrationClientCache().Remove(Guid.NewGuid(), Guid.NewGuid());

    [Fact]
    public void Set_AgainForTheSameClient_ReplacesTheSnapshot()
    {
        var cache = new IntegrationClientCache();
        var tenant = Guid.NewGuid();
        var id = Guid.NewGuid();
        cache.Set(tenant, Snapshot(id));
        var newer = new IntegrationClientSnapshot(id, "Renamed", "board", "Board", null, null);

        cache.Set(tenant, newer);

        Assert.True(cache.TryGet(tenant, id, out var found));
        Assert.Same(newer, found);
        Assert.Equal(1, cache.Count);
    }

    [Fact]
    public async Task Set_PastTheSweepThreshold_DropsExpiredEntries()
    {
        var cache = new IntegrationClientCache(TimeSpan.FromMilliseconds(20));
        var tenant = Guid.NewGuid();
        for (var i = 0; i < 1024; i++)
            cache.Set(tenant, Snapshot());
        await Task.Delay(80);

        cache.Set(tenant, Snapshot());

        Assert.Equal(1, cache.Count);
    }

    [Fact]
    public void ANonPositiveTimeToLive_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new IntegrationClientCache(TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => new IntegrationClientCache(TimeSpan.FromSeconds(-1)));
    }
}
