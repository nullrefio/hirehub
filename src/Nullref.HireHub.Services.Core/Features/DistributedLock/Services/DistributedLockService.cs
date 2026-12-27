using System.Collections.Concurrent;

namespace Nullref.HireHub.Services.Core.Features.DistributedLock.Services;

/// <summary>
/// A named, non-blocking lock shared by every host that runs the same background loop, so that only one of them does a piece of work per tick (the weekly digest loop takes one per tenant). A host that does not get the
/// lock skips the work; it never waits. The Postgres implementation (Hosting) is what production uses; <see cref="InMemoryDistributedLockService"/> is the single-process implementation for tests and tools. Registered as a
/// singleton by hand (never by lifetime attribute) so the lease state outlives a DI scope.
/// </summary>
public interface IDistributedLockService
{
    /// <summary>Tries to take the lock named <paramref name="name"/> without waiting. Returns a lease when this caller now holds it (dispose the lease to release it, <c>await using</c>), or null when somebody else holds it. Throws when the lock store cannot be reached; the caller treats that like any other failure of its tick.</summary>
    Task<IAsyncDisposable?> TryAcquire(string name, CancellationToken cancellationToken = default);
}

/// <summary>Process-local <see cref="IDistributedLockService"/>: the same contract (a second acquire of a held name fails, a disposed lease frees the name), with the state in one dictionary. For tests, the seeder and any host with a single instance.</summary>
public sealed class InMemoryDistributedLockService : IDistributedLockService
{
    private readonly ConcurrentDictionary<string, bool> _held = new();

    public Task<IAsyncDisposable?> TryAcquire(string name, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IAsyncDisposable? lease = _held.TryAdd(name, true) ? new Lease(this, name) : null;
        return Task.FromResult(lease);
    }

    private sealed class Lease(InMemoryDistributedLockService owner, string name) : IAsyncDisposable
    {
        private int _released;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0) owner._held.TryRemove(name, out _);
            return ValueTask.CompletedTask;
        }
    }
}
