using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.Client.Utilities;

/// <summary>Which facility a name or external id resolved to, and whether it had to be created.</summary>
public sealed record FacilityResolution(Guid FacilityId, string Name, bool Created);

/// <summary>
/// The facility lookup behind <c>IFacilityResolver</c> and the Integration API push (Chunk 57a). A static helper over the tenant context so JobService can use it without a new constructor
/// dependency (tests and MockData build JobService by hand).
/// </summary>
public static class FacilityLookup
{
    /// <summary>
    /// Finds the facility a bare name or an external id means, or creates it. The external id wins when it matches; otherwise the name is matched case-insensitively across the tenant (an active
    /// facility before a retired one, the oldest first; <paramref name="clientHint"/>, a client name, narrows it). With no match a facility is created under the client called
    /// <paramref name="clientHint"/> (or, without a hint, one with the facility's own name, kind Other), reusing an existing client of that name. Returns null when both name and external id are blank.
    /// Nothing is saved: the entities are added to the context for the caller's own <c>SaveChangesAsync</c>, so a whole batch of pushed jobs names a new facility once (the context's local view is
    /// checked before the database).
    /// </summary>
    public static async Task<FacilityResolution?> ResolveOrCreate(TenantDataContext.TenantDataContext context, string? name, string? externalId = null, string? clientHint = null)
    {
        var cleanName = Clean(name);
        var cleanExternalId = Clean(externalId);
        var cleanHint = Clean(clientHint);
        if (cleanName == null && cleanExternalId == null)
            return null;

        var existing = await Find(context, cleanName, cleanExternalId, cleanHint);
        if (existing != null)
        {
            // A facility first seen by name adopts the external id the job board now supplies.
            if (cleanExternalId != null && existing.ExternalId == null)
                existing.ExternalId = cleanExternalId;
            return new FacilityResolution(existing.Id, existing.Name, false);
        }

        var facilityName = Truncate(cleanName ?? cleanExternalId!, TenantEntity.Facility.MaxLengthValues.Name);
        var client = await FindOrCreateClient(context, Truncate(cleanHint ?? facilityName, TenantEntity.Client.MaxLengthValues.Name));
        var facility = new TenantEntity.Facility { ClientId = client.Id, Client = client, Name = facilityName, ExternalId = cleanExternalId };
        context.Facility.Add(facility);
        return new FacilityResolution(facility.Id, facility.Name, true);
    }

    /// <summary>The existing facility a name or external id means, or null. Read-only: creates and changes nothing, so a caller can ask before deciding whether a push is allowed. External id first, then name.</summary>
    public static async Task<TenantEntity.Facility?> Find(TenantDataContext.TenantDataContext context, string? name, string? externalId = null, string? clientHint = null)
    {
        var cleanName = Clean(name);
        var cleanExternalId = Clean(externalId);

        if (cleanExternalId != null)
        {
            var byExternalId = context.Facility.Local.FirstOrDefault(x => x.ExternalId == cleanExternalId)
                ?? await context.Facility.FirstOrDefaultAsync(x => x.ExternalId == cleanExternalId);
            if (byExternalId != null)
                return byExternalId;
        }

        return cleanName == null ? null : await FindByName(context, cleanName, Clean(clientHint));
    }

    /// <summary>The facility (with its client) to write onto a job or assignment from a <c>FacilityId</c>: 422 <c>facility_not_found</c> for an unknown id, 422 <c>facility_inactive</c> for a retired facility or
    /// client unless it is <paramref name="currentFacilityId"/> (a record may keep pointing at a facility that was retired after it was chosen). Null when <paramref name="facilityId"/> is null.</summary>
    public static async Task<TenantEntity.Facility?> RequireUsable(TenantDataContext.TenantDataContext context, Guid? facilityId, Guid? currentFacilityId)
    {
        if (facilityId == null)
            return null;

        var facility = await context.Facility.Include(x => x.Client).FirstOrDefaultAsync(x => x.Id == facilityId)
            ?? throw new CodedUnprocessableException("facility_not_found", "That facility does not exist.");
        if ((!facility.IsActive || facility.Client is { IsActive: false }) && facilityId != currentFacilityId)
            throw new CodedUnprocessableException("facility_inactive", "That facility has been retired. Choose another one.");

        return facility;
    }

    private static async Task<TenantEntity.Facility?> FindByName(TenantDataContext.TenantDataContext context, string name, string? clientHint)
    {
        var lower = name.ToLower();
        var hint = clientHint?.ToLower();

        var local = context.Facility.Local
            .Where(x => x.Name.ToLower() == lower && (hint == null || (x.Client?.Name ?? string.Empty).ToLower() == hint))
            .OrderByDescending(x => x.IsActive).FirstOrDefault();
        if (local != null)
            return local;

        return await context.Facility
            .Where(x => x.Name.ToLower() == lower && (hint == null || x.Client!.Name.ToLower() == hint))
            .OrderByDescending(x => x.IsActive).ThenBy(x => x.CreatedTimestamp).ThenBy(x => x.Id)
            .FirstOrDefaultAsync();
    }

    private static async Task<TenantEntity.Client> FindOrCreateClient(TenantDataContext.TenantDataContext context, string name)
    {
        var lower = name.ToLower();
        var existing = context.Client.Local.FirstOrDefault(x => x.Name.ToLower() == lower)
            ?? await context.Client.OrderByDescending(x => x.IsActive).ThenBy(x => x.CreatedTimestamp).ThenBy(x => x.Id)
                .FirstOrDefaultAsync(x => x.Name.ToLower() == lower);
        if (existing != null)
            return existing;

        var client = new TenantEntity.Client { Name = name, Kind = ClientKindConstants.Other };
        context.Client.Add(client);
        return client;
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
