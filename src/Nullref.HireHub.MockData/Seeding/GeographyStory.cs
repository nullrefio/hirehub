using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Geography.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 68a: where the candidates live. Runs once at the end (see <see cref="Finishing"/>), after every story has created its candidates, and gives each a home city, state and ZIP through the real
/// <see cref="CandidateService.SetHomeLocation"/> (so the ZIP centre is derived by <c>CandidateHomeLocation</c> and the change is audited); no coordinate is ever written here.
/// <para>
/// Deterministic and free of random numbers (so it never shifts the seed): the tenant's candidates are sorted by e-mail and the position decides the rare cases (one in 61 gets the well-formed unknown ZIP
/// <c>99999</c>, one in 9 gets no ZIP at all, so the "ZIP not recognised" and "Unknown location" states both exist); everyone else is placed from the profile's weighted
/// <see cref="DemoTenantProfile.HomeLocations"/> list by a stable hash of the e-mail. For a tenant with <see cref="DemoTenantProfile.TravelHomeLocations"/> 35% of the agency-database candidates (the clinicians placed
/// by <see cref="SpreadStory"/>, <see cref="RetentionStory"/>, <see cref="FallOffStory"/> ...) and 8% of the others come from the travel list instead (TX, FL, CA, NC, AZ, NY ...).
/// </para>
/// It then reads the result back on PostgreSQL (distance bands from the nearest facility with a point, facilities with and without a point) and logs it.
/// </summary>
public static class GeographyStory
{
    private const string AgencySource = "Agency database";

    public static async Task Run(SeedContext ctx, DateTime at)
    {
        if (ctx.Profile.HomeLocations.Count == 0)
            return;

        await TenantSetup.Step(ctx, ctx.Clamp(at), async () =>
        {
            ctx.As(ctx.AdminKey);
            var rows = (await ctx.TenantContext.Candidate.AsNoTracking().Select(x => new { x.Id, x.Email, x.Source }).ToListAsync())
                .OrderBy(x => x.Email ?? x.Id.ToString(), StringComparer.Ordinal).ToList();
            ctx.TenantContext.ChangeTracker.Clear();

            var local = ctx.Profile.HomeLocations;
            var travel = ctx.Profile.TravelHomeLocations;
            var unknown = 0;
            var none = 0;
            for (var i = 0; i < rows.Count; i++)
            {
                var key = rows[i].Email ?? rows[i].Id.ToString();
                SetCandidateHomeLocationModel model;
                if (i % 61 == 11)
                {
                    unknown++;
                    model = new() { HomeCity = "Portland", HomeState = "OR", HomePostalCode = "99999" };
                }
                else if (i % 9 == 4)
                {
                    none++;
                    continue;
                }
                else
                {
                    var useTravel = travel.Count > 0 && Hash(key + "#travel") % 100 < (string.Equals(rows[i].Source, AgencySource, StringComparison.Ordinal) ? 35 : 8);
                    var pick = Pick(useTravel ? travel : local, Hash(key));
                    model = new() { HomeCity = pick.City, HomeState = pick.State, HomePostalCode = pick.Zip };
                }

                await ctx.Candidate.SetHomeLocation(rows[i].Id, model);
            }

            await LogReadBack(ctx, rows.Count, unknown, none);
        });
    }

    /// <summary>The weighted pick: the hash modulo the total weight walks the cumulative weights, so the same e-mail always gets the same place.</summary>
    private static DemoHomeLocation Pick(IReadOnlyList<DemoHomeLocation> list, uint hash)
    {
        var slot = (int)(hash % (uint)list.Sum(x => x.Weight));
        foreach (var item in list)
        {
            if (slot < item.Weight)
                return item;
            slot -= item.Weight;
        }
        return list[^1];
    }

    /// <summary>FNV-1a over the UTF-8 bytes: stable across runs and machines (unlike <c>string.GetHashCode</c>).</summary>
    private static uint Hash(string text)
    {
        var hash = 2166136261u;
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(text.ToLowerInvariant()))
            hash = (hash ^ b) * 16777619u;
        return hash;
    }

    private static async Task LogReadBack(SeedContext ctx, int total, int unknown, int none)
    {
        var db = ctx.TenantContext;
        var facilities = await db.Facility.AsNoTracking().Select(x => new { x.Name, x.PostalCode, x.Latitude, x.Longitude }).ToListAsync();
        var points = facilities.Where(x => x.Latitude != null && x.Longitude != null).Select(x => new GeoPoint(x.Latitude!.Value, x.Longitude!.Value)).ToList();
        var candidates = await db.Candidate.AsNoTracking().Select(x => new { x.HomePostalCode, x.HomeLatitude, x.HomeLongitude }).ToListAsync();

        var withPoint = candidates.Where(x => x.HomeLatitude != null && x.HomeLongitude != null).ToList();
        var bands = new[] { 0, 0, 0, 0 }; // <= 15, <= 60, <= 150, further
        if (points.Count > 0)
        {
            foreach (var c in withPoint)
            {
                var miles = points.Min(f => GeoMath.DistanceMiles(new GeoPoint(c.HomeLatitude!.Value, c.HomeLongitude!.Value), f));
                bands[miles <= 15 ? 0 : miles <= 60 ? 1 : miles <= 150 ? 2 : 3]++;
            }
        }

        ctx.Logger.LogInformation(
            "Geography: {Total} candidates, {WithPoint} with a home point, {Unknown} with an unrecognised ZIP, {None} with no ZIP; nearest facility within 15 mi {B0}, 16-60 mi {B1}, 61-150 mi {B2}, over 150 mi {B3}; facilities {FacWith} with a point, {FacWithout} without ({Names})",
            total, withPoint.Count, candidates.Count(x => x.HomePostalCode != null && x.HomeLatitude == null), candidates.Count(x => x.HomePostalCode == null),
            bands[0], bands[1], bands[2], bands[3], points.Count, facilities.Count - points.Count, string.Join(", ", facilities.Where(x => x.Latitude == null).Select(x => x.Name)));
        if (unknown == 0 || none == 0)
            ctx.Logger.LogWarning("Geography: expected both an unknown-ZIP and a no-ZIP candidate among {Total}; got {Unknown} and {None}", total, unknown, none);
    }
}
