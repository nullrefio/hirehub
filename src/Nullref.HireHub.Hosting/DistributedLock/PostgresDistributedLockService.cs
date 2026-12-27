using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Nullref.HireHub.Services.Core.Features.DistributedLock.Services;

namespace Nullref.HireHub.Hosting.DistributedLock;

/// <summary>
/// <see cref="IDistributedLockService"/> over PostgreSQL session-level advisory locks (<c>pg_try_advisory_lock</c> / <c>pg_advisory_unlock</c>). Each lease owns ONE dedicated, unpooled connection for as long as it is held: an advisory
/// lock belongs to the session, so the same connection must unlock it, and a pooled connection would go back to the pool still holding it. Unpooled means that if the host dies, or the unlock fails, closing the socket frees the lock.
/// The lock key is the first 8 bytes of SHA-256 of the name, so every host derives the same bigint (<see cref="KeyFor"/>). Advisory locks are per database, and every host of one deployment shares the one database.
/// </summary>
public sealed class PostgresDistributedLockService(string connectionString, ILogger<PostgresDistributedLockService> logger) : IDistributedLockService
{
    private readonly string _connectionString = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ToString();

    /// <summary>The advisory-lock key for a lock name: stable across hosts, processes and restarts.</summary>
    public static long KeyFor(string name)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(name));
        return BinaryPrimitives.ReadInt64BigEndian(hash.AsSpan(0, 8));
    }

    public async Task<IAsyncDisposable?> TryAcquire(string name, CancellationToken cancellationToken = default)
    {
        var key = KeyFor(name);
        var connection = new NpgsqlConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("SELECT pg_try_advisory_lock(@key)", connection);
            command.Parameters.AddWithValue("key", key);
            var acquired = (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
            if (!acquired)
            {
                await connection.DisposeAsync();
                return null;
            }

            return new Lease(connection, key, name, logger);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private sealed class Lease(NpgsqlConnection connection, long key, string name, ILogger logger) : IAsyncDisposable
    {
        private int _released;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0) return;

            try
            {
                await using var command = new NpgsqlCommand("SELECT pg_advisory_unlock(@key)", connection);
                command.Parameters.AddWithValue("key", key);
                await command.ExecuteScalarAsync();
            }
            catch (Exception ex)
            {
                // Closing the unpooled connection below ends the session, which frees the lock anyway.
                logger.LogWarning(ex, "PostgresDistributedLockService: explicit unlock of {LockName} failed; closing the connection releases it.", name);
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}

/// <summary>Registers <see cref="IDistributedLockService"/> for a host that runs background loops on several instances (RestApi). Plain extension method, like the other Hosting registrations.</summary>
public static class DistributedLockRegistration
{
    public static IServiceCollection AddHireHubDistributedLock(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration["ConnectionString"]
            ?? throw new InvalidOperationException("Missing ConnectionString.");

        services.AddSingleton<IDistributedLockService>(provider =>
            new PostgresDistributedLockService(connectionString, provider.GetRequiredService<ILogger<PostgresDistributedLockService>>()));

        return services;
    }
}
