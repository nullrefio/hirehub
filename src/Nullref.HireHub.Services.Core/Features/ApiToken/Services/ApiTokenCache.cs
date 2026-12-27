using System.Collections.Concurrent;

namespace Nullref.HireHub.Services.Core.Features.ApiToken.Services;

public interface IApiTokenCache
{
    /// <summary>The cached identity for a token hash, or false when absent, past its TTL, or
    /// whose token has itself expired since it was cached.</summary>
    bool TryGet(string tokenHash, out ApiTokenIdentity identity);

    void Set(string tokenHash, ApiTokenIdentity identity);

    void Remove(string tokenHash);
}

/// <summary>
/// The in-memory cache that keeps token validation from hitting the Admin DB on every HTTP
/// request. Thread-safe (ConcurrentDictionary), process-local and singleton.
///
/// Rules that matter: keyed by the token HASH, never the raw token; only POSITIVE results are
/// stored (an unknown/expired token is never cached, so a revoked or mistyped token cannot be
/// "remembered" as valid or invalid); each entry has an absolute time-to-live (default 5
/// minutes, not sliding, so a token cannot stay cached forever by being used constantly); and each
/// entry also carries the token's own ExpiresAt, which is re-checked on EVERY hit, so a token that
/// expires stops working at that instant rather than up to a TTL later.
///
/// Revocation: <see cref="Remove"/> (called by ApiTokenService.Delete) makes it immediate in THIS
/// process. With several API instances the others keep serving the token until their entry's TTL
/// lapses, i.e. up to 5 minutes - a known, accepted gap.
/// </summary>
[SingletonLifetime]
public class ApiTokenCache : IApiTokenCache
{
    public static readonly TimeSpan DefaultTimeToLive = TimeSpan.FromMinutes(5);

    /// <summary>Above this many entries a Set first drops expired ones, so a stream of distinct
    /// valid tokens over time cannot grow the dictionary without bound.</summary>
    private const int SweepThreshold = 1024;

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly TimeSpan _timeToLive;

    /// <summary>The DI constructor: production 5-minute TTL.</summary>
    public ApiTokenCache() : this(DefaultTimeToLive) { }

    /// <summary>Lets tests use a tiny TTL.</summary>
    public ApiTokenCache(TimeSpan timeToLive)
    {
        if (timeToLive <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeToLive));
        _timeToLive = timeToLive;
    }

    public int Count => _entries.Count;

    public bool TryGet(string tokenHash, out ApiTokenIdentity identity)
    {
        identity = null!;
        if (!_entries.TryGetValue(tokenHash, out var entry))
            return false;

        var now = DateTime.UtcNow;
        var tokenExpired = entry.Identity.ExpiresAt.HasValue && entry.Identity.ExpiresAt.Value <= now;
        if (entry.CachedUntil <= now || tokenExpired)
        {
            // Remove only this exact entry: a concurrent Set may already have replaced it.
            _entries.TryRemove(new KeyValuePair<string, Entry>(tokenHash, entry));
            return false;
        }

        identity = entry.Identity;
        return true;
    }

    public void Set(string tokenHash, ApiTokenIdentity identity)
    {
        if (_entries.Count >= SweepThreshold)
            Sweep();

        _entries[tokenHash] = new Entry(identity, DateTime.UtcNow + _timeToLive);
    }

    public void Remove(string tokenHash) => _entries.TryRemove(tokenHash, out _);

    private void Sweep()
    {
        var now = DateTime.UtcNow;
        foreach (var pair in _entries)
        {
            if (pair.Value.CachedUntil <= now
                || (pair.Value.Identity.ExpiresAt.HasValue && pair.Value.Identity.ExpiresAt.Value <= now))
                _entries.TryRemove(pair);
        }
    }

    private sealed record Entry(ApiTokenIdentity Identity, DateTime CachedUntil);
}
