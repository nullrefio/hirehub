using System.Collections.Concurrent;

namespace Nullref.HireHub.IntegrationApi.Limits;

/// <summary>
/// The failed-authentication limiter of INTEGRATION-API-SPEC.md section 7 (Chunk 46f): a per-client-address fixed window that counts
/// FAILED authentications only (a bad, expired or revoked token costs one indexed Admin-DB lookup, and this bounds a flood of
/// them; it also closes Chunk 45's known gap). In-memory and per process: with several instances an address gets the limit
/// per instance, which is still a bound. A successful request never counts and never resets the count.
/// Once an address has used up the window every further request from it under /api is refused BEFORE any token lookup until the
/// window ends (the refused requests do not extend the window).
/// </summary>
public sealed class FailedAuthenticationLimiter(TimeProvider timeProvider)
{
    /// <summary>A hard bound on remembered addresses, so a flood from many addresses cannot grow memory without limit. When it is hit
    /// after sweeping expired windows, new addresses are simply not tracked (fail open) rather than evicting a counter that is blocking.</summary>
    private const int MaxTrackedAddresses = 100_000;

    private readonly ConcurrentDictionary<string, Window> _windows = new();
    private long _lastSweepTicks;

    /// <summary>The number of addresses currently remembered (tests).</summary>
    public int TrackedAddresses => _windows.Count;

    /// <summary>Whether <paramref name="address"/> may make another request; when not, <paramref name="retryAfter"/> is the time to the end of its window.</summary>
    public bool IsBlocked(string address, int limit, TimeSpan window, out TimeSpan retryAfter)
    {
        retryAfter = TimeSpan.Zero;
        if (!_windows.TryGetValue(address, out var entry))
            return false;

        var now = timeProvider.GetUtcNow();
        lock (entry)
        {
            if (now - entry.Start >= window)
                return false;
            if (entry.Count < limit)
                return false;

            retryAfter = entry.Start + window - now;
            return true;
        }
    }

    /// <summary>Records one failed authentication from <paramref name="address"/>.</summary>
    public void RecordFailure(string address, TimeSpan window)
    {
        var now = timeProvider.GetUtcNow();
        Sweep(now, window);

        if (!_windows.TryGetValue(address, out var entry))
        {
            if (_windows.Count >= MaxTrackedAddresses)
                return;
            entry = _windows.GetOrAdd(address, _ => new Window(now));
        }

        lock (entry)
        {
            if (now - entry.Start >= window)
            {
                entry.Start = now;
                entry.Count = 0;
            }

            entry.Count++;
        }
    }

    private void Sweep(DateTimeOffset now, TimeSpan window)
    {
        var last = Interlocked.Read(ref _lastSweepTicks);
        if (now.UtcTicks - last < window.Ticks || Interlocked.CompareExchange(ref _lastSweepTicks, now.UtcTicks, last) != last)
            return;

        foreach (var (address, entry) in _windows)
        {
            bool expired;
            lock (entry)
                expired = now - entry.Start >= window;
            if (expired)
                _windows.TryRemove(address, out _);
        }
    }

    private sealed class Window(DateTimeOffset start)
    {
        public DateTimeOffset Start { get; set; } = start;
        public int Count { get; set; }
    }
}
