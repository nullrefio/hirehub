using System.Collections.Concurrent;

namespace Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

public interface IIntegrationClientCache
{
    /// <summary>The cached snapshot of a tenant's client, or false when absent or past its TTL.</summary>
    bool TryGet(Guid tenantId, Guid clientId, out IntegrationClientSnapshot snapshot);

    void Set(Guid tenantId, IntegrationClientSnapshot snapshot);

    void Remove(Guid tenantId, Guid clientId);
}

/// <summary>
/// The in-memory cache that keeps the IntegrationApi from reading the tenant schema on every request
/// (INTEGRATION-API-SPEC.md section 4). Modelled on ApiTokenCache: thread-safe, process-local, singleton,
/// keyed by (tenant, client), and only POSITIVE results are stored - a missing or inactive client is never
/// cached, so the kill switch cannot be "remembered" past a reactivation. Each entry has an absolute (not
/// sliding) time-to-live, default ONE minute.
///
/// Eviction: <see cref="Remove"/> (called by IntegrationClientService on update, deactivate and activate)
/// makes a change effective at once in THIS process. With several IntegrationApi instances the others
/// keep serving a client until their entry's TTL lapses, i.e. up to one minute - a known, accepted lag
/// (deactivating a client therefore takes at most a minute to reach every instance).
/// </summary>
[SingletonLifetime]
public class IntegrationClientCache : IIntegrationClientCache
{
    public static readonly TimeSpan DefaultTimeToLive = TimeSpan.FromMinutes(1);

    /// <summary>Above this many entries a Set first drops expired ones, so the dictionary cannot grow
    /// without bound.</summary>
    private const int SweepThreshold = 1024;

    private readonly ConcurrentDictionary<(Guid TenantId, Guid ClientId), Entry> _entries = new();
    private readonly TimeSpan _timeToLive;

    /// <summary>The DI constructor: production one-minute TTL.</summary>
    public IntegrationClientCache() : this(DefaultTimeToLive) { }

    /// <summary>Lets tests use a tiny TTL.</summary>
    public IntegrationClientCache(TimeSpan timeToLive)
    {
        if (timeToLive <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeToLive));
        _timeToLive = timeToLive;
    }

    public int Count => _entries.Count;

    public bool TryGet(Guid tenantId, Guid clientId, out IntegrationClientSnapshot snapshot)
    {
        snapshot = null!;
        var key = (tenantId, clientId);
        if (!_entries.TryGetValue(key, out var entry))
            return false;

        if (entry.CachedUntil <= DateTime.UtcNow)
        {
            // Remove only this exact entry: a concurrent Set may already have replaced it.
            _entries.TryRemove(new KeyValuePair<(Guid, Guid), Entry>(key, entry));
            return false;
        }

        snapshot = entry.Snapshot;
        return true;
    }

    public void Set(Guid tenantId, IntegrationClientSnapshot snapshot)
    {
        if (_entries.Count >= SweepThreshold)
            Sweep();

        _entries[(tenantId, snapshot.Id)] = new Entry(snapshot, DateTime.UtcNow + _timeToLive);
    }

    public void Remove(Guid tenantId, Guid clientId) => _entries.TryRemove((tenantId, clientId), out _);

    private void Sweep()
    {
        var now = DateTime.UtcNow;
        foreach (var pair in _entries)
        {
            if (pair.Value.CachedUntil <= now)
                _entries.TryRemove(pair);
        }
    }

    private sealed record Entry(IntegrationClientSnapshot Snapshot, DateTime CachedUntil);
}
