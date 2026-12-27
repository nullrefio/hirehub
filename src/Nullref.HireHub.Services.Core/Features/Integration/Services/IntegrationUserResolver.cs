using Nullref.HireHub.Services.Core.Features.Integration.Models;
using Nullref.HireHub.Services.Core.Features.IntegrationClient.Services;

namespace Nullref.HireHub.Services.Core.Features.Integration.Services;

/// <summary>
/// Turns the client's own user ids into HireHub user ids for the jobs and applications it pushes (M20): a job's recruiter, hiring team and
/// other actors, an application's assignee. Only users THIS client linked through <c>POST /users:batch</c> resolve; another client's id,
/// a HireHub-only user and an unknown id are indistinguishable (422 <c>user_not_found</c>), and a deactivated user is 422 <c>user_inactive</c>
/// (a push never assigns work to somebody who cannot sign in). Read-only: it never creates or changes a user.
/// </summary>
public interface IIntegrationUserResolver
{
    /// <summary>The HireHub user ids of <paramref name="externalIds"/> (same order, trimmed). <paramref name="field"/> names the payload member in the error.</summary>
    Task<List<Guid>> Resolve(string field, IReadOnlyCollection<string> externalIds);

    /// <summary>One id; null or blank in means null out.</summary>
    Task<Guid?> ResolveOptional(string field, string? externalId);

    /// <summary>The HireHub ids of every user this client has linked (used to tell the client's own actors from the ones recruiters added).</summary>
    Task<HashSet<Guid>> LinkedUserIds();

    /// <summary>What this client's users are, for a whole batch at once: the user and whether the account is active, for each of
    /// <paramref name="externalIds"/> this client has linked (two queries however many ids). Ids that are unknown are simply missing from the result;
    /// <see cref="ResolveFrom"/> turns that into the per-item error.</summary>
    Task<Dictionary<string, ResolvedIntegrationUser>> Lookup(IReadOnlyCollection<string> externalIds);

    /// <summary>The same answer as <see cref="Resolve"/> (same order, same 422 <c>user_not_found</c> / <c>user_inactive</c>), taken from a
    /// <see cref="Lookup"/> instead of the database, so a batch of jobs resolves every item's people without a query per item.</summary>
    List<Guid> ResolveFrom(string field, IReadOnlyCollection<string> externalIds, IReadOnlyDictionary<string, ResolvedIntegrationUser> lookup);
}

/// <summary>One of the client's linked users, as <see cref="IIntegrationUserResolver.Lookup"/> found it.</summary>
public readonly record struct ResolvedIntegrationUser(Guid UserId, bool IsActive);

[ScopedLifetime]
public class IntegrationUserResolver(IServiceConfiguration serviceConfiguration, IIntegrationClientContextService clientContext)
    : ServiceBase(serviceConfiguration), IIntegrationUserResolver
{
    public async Task<Guid?> ResolveOptional(string field, string? externalId)
        => string.IsNullOrWhiteSpace(externalId) ? null : (await Resolve(field, [externalId])).Single();

    public async Task<List<Guid>> Resolve(string field, IReadOnlyCollection<string> externalIds)
    {
        if (externalIds.Count == 0)
            return [];

        if (!clientContext.HasClient)
            throw new InvalidOperationException("No integration client is bound to this request.");

        var wanted = externalIds.Select(x => x.Trim()).ToList();
        foreach (var id in wanted)
        {
            if (!IntegrationExternalId.IsValid(id))
                throw new Nullref.Common.ModelBases.Exceptions.RequestValidationException(field, $"{field} must hold external user ids of 1 to {IntegrationExternalId.MaxLength} characters from A-Z, a-z, 0-9, '.', '_', ':' and '-'.");
        }

        return ResolveFrom(field, wanted, await Lookup(wanted));
    }

    public async Task<Dictionary<string, ResolvedIntegrationUser>> Lookup(IReadOnlyCollection<string> externalIds)
    {
        var clientId = clientContext.HasClient
            ? clientContext.ClientId!.Value
            : throw new InvalidOperationException("No integration client is bound to this request.");

        var distinct = externalIds.Select(x => x.Trim()).Distinct(StringComparer.Ordinal).ToList();
        if (distinct.Count == 0)
            return new Dictionary<string, ResolvedIntegrationUser>(StringComparer.Ordinal);

        var references = await TenantContext.ExternalReference.AsNoTracking()
            .Where(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.User && distinct.Contains(x.ExternalId))
            .Select(x => new { x.ExternalId, x.LocalId })
            .ToListAsync();
        var byExternal = references.ToDictionary(x => x.ExternalId, x => x.LocalId, StringComparer.Ordinal);

        var localIds = byExternal.Values.ToList();
        var active = localIds.Count == 0
            ? []
            : await TenantContext.UserAccount.AsNoTracking()
                .Where(x => localIds.Contains(x.UserId))
                .ToDictionaryAsync(x => x.UserId, x => x.IsActive);

        return byExternal.ToDictionary(
            x => x.Key,
            x => new ResolvedIntegrationUser(x.Value, active.TryGetValue(x.Value, out var isActive) && isActive),
            StringComparer.Ordinal);
    }

    public List<Guid> ResolveFrom(string field, IReadOnlyCollection<string> externalIds, IReadOnlyDictionary<string, ResolvedIntegrationUser> lookup)
    {
        var wanted = externalIds.Select(x => x.Trim()).ToList();
        var distinct = wanted.Distinct(StringComparer.Ordinal).ToList();

        var missing = distinct.Where(x => !lookup.ContainsKey(x)).ToList();
        if (missing.Count > 0)
            throw new CodedUnprocessableException("user_not_found", $"{field}: no user with external id {string.Join(", ", missing.Select(x => $"'{x}'"))} exists for this client. Push the user with PUT /users/{{externalId}} first.");

        var inactive = distinct.Where(x => !lookup[x].IsActive).ToList();
        if (inactive.Count > 0)
            throw new CodedUnprocessableException("user_inactive", $"{field}: user {string.Join(", ", inactive.Select(x => $"'{x}'"))} is deactivated. Reactivate the user first, or leave them out.");

        return wanted.Select(x => lookup[x].UserId).ToList();
    }

    public async Task<HashSet<Guid>> LinkedUserIds()
    {
        var clientId = clientContext.ClientId;
        if (clientId == null)
            return [];

        return (await TenantContext.ExternalReference.AsNoTracking()
                .Where(x => x.IntegrationClientId == clientId && x.EntityType == ExternalEntityTypeConstants.User)
                .Select(x => x.LocalId)
                .ToListAsync())
            .ToHashSet();
    }
}
