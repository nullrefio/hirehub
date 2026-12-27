using System.Collections.Concurrent;

namespace Nullref.HireHub.Services.Core.Features.MobileAuth.Services;

/// <summary>Per-email brute-force lockout of the mobile staff login (MOBILE-APP-PLAN.md section 8): after <see cref="MaxFailures"/> failed attempts
/// within <see cref="Window"/> the e-mail is locked out until the oldest failure ages out. It counts every e-mail the same way, known or not, so it
/// reveals nothing about which accounts exist. In memory and per process (the mobile host is a single instance); the per-IP limiter in front of it
/// is the other half.</summary>
public interface IStaffLoginThrottle
{
    bool IsLockedOut(string emailNormalized);

    void RecordFailure(string emailNormalized);

    /// <summary>A successful sign-in forgets the failures.</summary>
    void Reset(string emailNormalized);
}

[SingletonLifetime]
public class StaffLoginThrottle : IStaffLoginThrottle
{
    public const int MaxFailures = 10;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    private const int PruneAbove = 5000;

    private readonly ConcurrentDictionary<string, Queue<DateTime>> _failures = new(StringComparer.Ordinal);

    public bool IsLockedOut(string emailNormalized)
    {
        if (!_failures.TryGetValue(emailNormalized, out var queue))
            return false;

        lock (queue)
        {
            Trim(queue, DateTime.UtcNow);
            return queue.Count >= MaxFailures;
        }
    }

    public void RecordFailure(string emailNormalized)
    {
        var now = DateTime.UtcNow;
        if (_failures.Count > PruneAbove)
            Prune(now);

        var queue = _failures.GetOrAdd(emailNormalized, _ => new Queue<DateTime>());
        lock (queue)
        {
            Trim(queue, now);
            queue.Enqueue(now);
        }
    }

    public void Reset(string emailNormalized) => _failures.TryRemove(emailNormalized, out _);

    private static void Trim(Queue<DateTime> queue, DateTime now)
    {
        while (queue.Count > 0 && now - queue.Peek() > Window)
            queue.Dequeue();
    }

    private void Prune(DateTime now)
    {
        foreach (var (key, queue) in _failures)
        {
            lock (queue)
            {
                Trim(queue, now);
                if (queue.Count == 0)
                    _failures.TryRemove(key, out _);
            }
        }
    }
}
