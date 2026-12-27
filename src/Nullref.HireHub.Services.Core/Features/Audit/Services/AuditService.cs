using Nullref.Common.EFFunctional;
using Nullref.HireHub.Services.Core.Features.Audit.Models;
using Nullref.HireHub.Services.Core.Features.Audit.Utilities;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

namespace Nullref.HireHub.Services.Core.Features.Audit.Services;

public interface IAuditService
{
    /// <summary>Writes one AuditEntry row and extends the hash chain. Never throws-and-swallows
    /// internally - if this fails, the caller's action must fail too (an unaudited "successful"
    /// read/write is worse than a failed request). RestApi/AGENTS.md documents which actions
    /// call this and how (TIER0-CHUNK3-SPEC.md §6/§7).</summary>
    Task Log(AuditSubjectTypeConstants subjectType, Guid subjectId, AuditActionConstants action,
        DataClassConstants dataClass, PurposeCodeConstants purposeCode,
        AuditResultConstants result = AuditResultConstants.Success);

    /// <summary>Writes the rows N sequential <see cref="Log"/> calls would (same hash chain), in one transaction and
    /// two SaveChanges. An empty collection does nothing. Internal callers only (no CQRS attribute).</summary>
    Task LogMany(IReadOnlyCollection<AuditLogEntry> entries);

    [QueryMethod]
    Task<PaginatedResponseModel<AuditEntryModel>> Search(AuditEntrySearchModel query);
}

/// <summary>
/// The single place every audited write and the [Audited] action filter call through
/// (TIER0-CHUNK3-SPEC.md §6). Derives from ServiceBase like every other tenant-scoped service —
/// it has ordinary access to TenantContext (where AuditEntry lives) and nothing else. It does
/// NOT take DemographicDataContextType: this service logs that a demographic read happened, it
/// never reads the demographic data itself (Features/Demographic/Services/DemographicDataService
/// is the only code with that dependency).
/// </summary>
[ScopedLifetime]
public class AuditService : ServiceBase, IAuditService
{
    private readonly IIntegrationClientContextService? _clientContext;

    /// <summary>For callers that build the service by hand (tests, MockData): no machine actor, so every entry is a
    /// staff / public one.</summary>
    public AuditService(IServiceConfiguration serviceConfiguration)
        : this(serviceConfiguration, null)
    {
    }

    /// <summary>The DI constructor. <paramref name="clientContext"/> is filled by the IntegrationApi's middleware for a
    /// request authenticated by an API token (Chunk 46d): every entry written during that request then records the token and
    /// the integration client as the actor. It is registered but empty in the RestApi.</summary>
    public AuditService(IServiceConfiguration serviceConfiguration, IIntegrationClientContextService? clientContext)
        : base(serviceConfiguration)
    {
        _clientContext = clientContext;
    }

    public async Task Log(AuditSubjectTypeConstants subjectType, Guid subjectId, AuditActionConstants action,
        DataClassConstants dataClass, PurposeCodeConstants purposeCode,
        AuditResultConstants result = AuditResultConstants.Success)
    {
        // RequestId/IpAddress come off IUserContextService (populated once per request by
        // RestApi's UserContextMiddleware), not a direct IHttpContextAccessor dependency -
        // Services.Core has no ASP.NET Core reference and TIER0-CHUNK3-SPEC.md doesn't add one
        // just for this (see UserContextService.RequestId's doc comment).
        var actorUserId = UserContextService.UserId == Guid.Empty ? (Guid?)null : UserContextService.UserId;
        //var requestId = string.IsNullOrEmpty(UserContextService.RequestId) ? Guid.NewGuid().ToString() : UserContextService.RequestId;
        var ipAddress = UserContextService.IpAddress;

        // Chunk 46d: a machine write is attributed to the token and the client, not left anonymous. Only ever set when
        // the request really carries a bound client (IIntegrationClientContextService.HasClient).
        Guid? actorApiTokenId = null;
        Guid? actorIntegrationClientId = null;
        if (_clientContext is { HasClient: true })
        {
            actorIntegrationClientId = _clientContext.ClientId;
            actorApiTokenId = _clientContext.TokenId is { } tokenId && tokenId != Guid.Empty ? tokenId : null;
        }

        // The advisory lock + explicit transaction only mean something against a real Postgres
        // connection - the EF Core InMemory provider (Services.Core.Tests) has no transactions
        // or raw SQL to execute, and running under it should still exercise the hash-chain LOGIC
        // (TIER0-CHUNK3-SPEC.md §10) even though it can't exercise the concurrency guarantee.
        var isRelational = TenantContext.Database.IsRelational();

        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction = null;
        if (isRelational)
        {
            transaction = await TenantContext.Database.BeginTransactionAsync();
            // Keyed by the tenant's own schema name, so tenants never contend with each other -
            // only with themselves (TIER0-CHUNK3-SPEC.md §0).
            await TenantContext.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext(current_schema()));");
        }

        try
        {
            var previous = await TenantContext.AuditEntry
                .OrderByDescending(x => x.SequenceNumber)
                .FirstOrDefaultAsync();

            var entry = new TenantDataContext.Entity.AuditEntry
            {
                ActorUserId = actorUserId,
                ActorApiTokenId = actorApiTokenId,
                ActorIntegrationClientId = actorIntegrationClientId,
                SubjectType = subjectType,
                SubjectId = subjectId,
                Action = action,
                DataClass = dataClass,
                PurposeCode = purposeCode,
                // Whole microseconds: Postgres timestamptz stores microseconds while DateTime.UtcNow has 100 ns ticks, and
                // OccurredAt is part of the hash (as "O" text), so a row hashed with the extra ticks could never be
                // re-verified from what the database gives back. (Rows written before 46d may carry that flaw.)
                OccurredAt = new DateTime(DateTime.UtcNow.Ticks / 10 * 10, DateTimeKind.Utc),
                RequestId = "-",
                IpAddress = ipAddress,
                Result = result,
                PreviousHash = previous?.Hash,
                Hash = string.Empty, // placeholder - SequenceNumber isn't known until after insert
            };

            TenantContext.AuditEntry.Add(entry);
            await TenantContext.SaveChangesAsync();

            entry.Hash = AuditEntryHasher.Compute(entry);
            await TenantContext.SaveChangesAsync();

            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
        }
        catch
        {
            if (transaction != null)
            {
                await transaction.RollbackAsync();
            }
            throw;
        }
        finally
        {
            if (transaction != null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    public async Task LogMany(IReadOnlyCollection<AuditLogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0)
            return;

        var actorUserId = UserContextService.UserId == Guid.Empty ? (Guid?)null : UserContextService.UserId;
        var ipAddress = UserContextService.IpAddress;

        Guid? actorApiTokenId = null;
        Guid? actorIntegrationClientId = null;
        if (_clientContext is { HasClient: true })
        {
            actorIntegrationClientId = _clientContext.ClientId;
            actorApiTokenId = _clientContext.TokenId is { } tokenId && tokenId != Guid.Empty ? tokenId : null;
        }

        var isRelational = TenantContext.Database.IsRelational();

        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction = null;
        if (isRelational)
        {
            transaction = await TenantContext.Database.BeginTransactionAsync();
            await TenantContext.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext(current_schema()));");
        }

        try
        {
            var previous = await TenantContext.AuditEntry
                .OrderByDescending(x => x.SequenceNumber)
                .FirstOrDefaultAsync();

            var added = new List<TenantDataContext.Entity.AuditEntry>(entries.Count);
            foreach (var item in entries)
            {
                var entry = new TenantDataContext.Entity.AuditEntry
                {
                    ActorUserId = actorUserId,
                    ActorApiTokenId = actorApiTokenId,
                    ActorIntegrationClientId = actorIntegrationClientId,
                    SubjectType = item.SubjectType,
                    SubjectId = item.SubjectId,
                    Action = item.Action,
                    DataClass = item.DataClass,
                    PurposeCode = item.PurposeCode,
                    OccurredAt = new DateTime(DateTime.UtcNow.Ticks / 10 * 10, DateTimeKind.Utc),
                    RequestId = "-",
                    IpAddress = ipAddress,
                    Result = item.Result,
                    PreviousHash = previous?.Hash,
                    Hash = string.Empty, // placeholder - SequenceNumber isn't known until after insert
                };
                added.Add(entry);
            }

            TenantContext.AuditEntry.AddRange(added);
            await TenantContext.SaveChangesAsync();

            // Insert order is not guaranteed to equal add order, so chain by the sequence numbers the database assigned.
            var ordered = added.OrderBy(x => x.SequenceNumber).ToList();
            var previousHash = previous?.Hash;
            foreach (var entry in ordered)
            {
                entry.PreviousHash = previousHash;
                entry.Hash = AuditEntryHasher.Compute(entry);
                previousHash = entry.Hash;
            }

            await TenantContext.SaveChangesAsync();

            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
        }
        catch
        {
            if (transaction != null)
            {
                await transaction.RollbackAsync();
            }
            throw;
        }
        finally
        {
            if (transaction != null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    public async Task<PaginatedResponseModel<AuditEntryModel>> Search(AuditEntrySearchModel query)
    {
        query.Validate();

        return await TenantContext.AuditEntry
            .AsNoTracking()
            .WhereNotNull(query.SubjectType, value => x => x.SubjectType == value)
            .WhereNotNull(query.SubjectId, value => x => x.SubjectId == value)
            .WhereNotNull(query.From, value => x => x.OccurredAt >= value)
            .WhereNotNull(query.To, value => x => x.OccurredAt <= value)
            .OrderByDescending(x => x.SequenceNumber)
            .Mapper(query, x => x.ToModel())
            .ApplySearch()
            .ApplySort()
            .ToPagedModel();
    }
}
