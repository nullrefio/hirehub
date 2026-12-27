using Nullref.HireHub.Services.Core.Features.ApiToken.Services;

namespace Nullref.HireHub.Services.Core.Tests.Features.ApiToken.Services;

public class ApiTokenCacheTests
{
    private static ApiTokenIdentity Identity(DateTime? expiresAt = null) => new(Guid.NewGuid(), Guid.NewGuid(), "n", expiresAt, Guid.NewGuid());

    [Fact]
    public void TryGet_AfterSet_ReturnsTheIdentity()
    {
        var cache = new ApiTokenCache();
        var identity = Identity();

        cache.Set("h", identity);

        Assert.True(cache.TryGet("h", out var found));
        Assert.Same(identity, found);
    }

    [Fact]
    public void TryGet_UnknownKey_IsAMiss()
        => Assert.False(new ApiTokenCache().TryGet("nope", out _));

    [Fact]
    public void Remove_EvictsTheEntry()
    {
        var cache = new ApiTokenCache();
        cache.Set("h", Identity());

        cache.Remove("h");

        Assert.False(cache.TryGet("h", out _));
    }

    [Fact]
    public void TryGet_AfterTheTtl_IsAMiss_AndDropsTheEntry()
    {
        var cache = new ApiTokenCache(TimeSpan.FromMilliseconds(100));
        cache.Set("h", Identity());
        Assert.True(cache.TryGet("h", out _));

        Thread.Sleep(250);

        Assert.False(cache.TryGet("h", out _));
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void TryGet_TokenExpiryIsRecheckedOnEveryHit_EvenInsideTheTtl()
    {
        var cache = new ApiTokenCache(TimeSpan.FromMinutes(5));
        cache.Set("h", Identity(DateTime.UtcNow.AddMilliseconds(200)));
        Assert.True(cache.TryGet("h", out _));

        Thread.Sleep(400);

        Assert.False(cache.TryGet("h", out _));
    }

    [Fact]
    public void Set_AlreadyExpiredIdentity_IsNeverServed()
    {
        var cache = new ApiTokenCache();
        cache.Set("h", Identity(DateTime.UtcNow.AddSeconds(-1)));

        Assert.False(cache.TryGet("h", out _));
    }

    [Fact]
    public void Constructor_NonPositiveTtl_IsRejected()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new ApiTokenCache(TimeSpan.Zero));

    [Fact]
    public void DefaultTtl_IsFiveMinutes()
        => Assert.Equal(TimeSpan.FromMinutes(5), ApiTokenCache.DefaultTimeToLive);

    [Fact]
    public void ConcurrentSetGetAndRemove_DoNotThrowOrCorrupt()
    {
        var cache = new ApiTokenCache(TimeSpan.FromMilliseconds(20));
        var errors = new System.Collections.Concurrent.ConcurrentBag<Exception>();

        Parallel.For(0, 16, worker =>
        {
            try
            {
                for (var i = 0; i < 2000; i++)
                {
                    var key = $"k{(worker * 7 + i) % 50}";
                    switch (i % 3)
                    {
                        case 0: cache.Set(key, Identity()); break;
                        case 1: cache.TryGet(key, out _); break;
                        default: cache.Remove(key); break;
                    }
                }
            }
            catch (Exception ex) { errors.Add(ex); }
        });

        Assert.Empty(errors);
        cache.Set("final", Identity());
        Assert.True(cache.TryGet("final", out _));
    }

    [Fact]
    public void Set_ManyDistinctExpiredEntries_AreSweptSoTheCacheDoesNotGrowWithoutBound()
    {
        var cache = new ApiTokenCache(TimeSpan.FromMilliseconds(10));
        for (var i = 0; i < 1024; i++)
            cache.Set($"k{i}", Identity());

        Thread.Sleep(50);
        cache.Set("trigger", Identity());

        Assert.Equal(1, cache.Count);
    }
}

public class ApiTokenHasherTests
{
    [Fact]
    public void Hash_IsLowercaseSha256Hex()
    {
        // SHA-256("abc"), the standard test vector.
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", ApiTokenHasher.Hash("abc"));
    }

    [Fact]
    public void Hash_IsDeterministic_64CharsAndSensitiveToTheInput()
    {
        var hash = ApiTokenHasher.Hash("hh_x");

        Assert.Equal(hash, ApiTokenHasher.Hash("hh_x"));
        Assert.Equal(64, hash.Length);
        Assert.Equal(hash.ToLowerInvariant(), hash);
        Assert.NotEqual(hash, ApiTokenHasher.Hash("hh_y"));
    }

    [Fact]
    public void Hash_MatchesTheCandidateLoginTokenHasherShape()
        => Assert.Equal(
            Nullref.HireHub.Services.Core.Features.CandidateAuth.Services.CandidateLoginTokenHasher.Hash("t"),
            ApiTokenHasher.Hash("t"));
}
