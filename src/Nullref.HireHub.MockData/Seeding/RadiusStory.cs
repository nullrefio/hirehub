using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Geography.Models;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 68c: the radius demos need candidates on both sides of the company's 50-mile "Local" line. A late post-pass (runs from <see cref="Finishing"/> right after <see cref="GeographyStory"/>), deterministic and free
/// of random numbers, so it shifts no draw of the shared Rng. It re-homes a handful of EXISTING candidates who already have a live application (no stage tickets, candidates or jobs are created, so no earlier
/// read-back moves) through the real <see cref="CandidateService.SetHomeLocation"/>; the ZIP centre is derived by <c>CandidateHomeLocation</c>, nothing is written directly. Cedar Grove only (the tenant with the 50-mile setting).
/// <list type="bullet">
/// <item>Registered Nurse - ICU (Riverside, 97201): Gresham 97030 (12 mi, Local), Stayton 97383 (49), Mill City 97384 (50, inclusive: Local), Tillamook 97141 (51), Hood River 97031 (53), Sacramento 95817 (485).</item>
/// <item>Locum Family Medicine Physician (Hood River clinic, 97031): Portland 97201 (53 mi, NOT Local: the boundary demo) and Gresham 97030 (41 mi, Local).</item>
/// </list>
/// The candidates are the first live (Active-stage) applicants of each job in e-mail order who have no assignment and no availability record, so the choice is stable from run to run.
/// </summary>
public static class RadiusStory
{
    private sealed record Placement(string JobTitle, string FacilityName, string City, string State, string Zip);

    private static readonly Placement[] Placements =
    [
        new("Registered Nurse - ICU", "Cedar Grove Riverside Medical Center", "Gresham", "OR", "97030"),
        new("Registered Nurse - ICU", "Cedar Grove Riverside Medical Center", "Stayton", "OR", "97383"),
        new("Registered Nurse - ICU", "Cedar Grove Riverside Medical Center", "Mill City", "OR", "97384"),
        new("Registered Nurse - ICU", "Cedar Grove Riverside Medical Center", "Tillamook", "OR", "97141"),
        new("Registered Nurse - ICU", "Cedar Grove Riverside Medical Center", "Hood River", "OR", "97031"),
        new("Registered Nurse - ICU", "Cedar Grove Riverside Medical Center", "Sacramento", "CA", "95817"),
        new("Locum Family Medicine Physician", "Cedar Grove Hood River Clinic", "Portland", "OR", "97201"),
        new("Locum Family Medicine Physician", "Cedar Grove Hood River Clinic", "Gresham", "OR", "97030"),
    ];

    public static async Task Run(SeedContext ctx, DateTime at)
    {
        if (!ctx.Profile.IsHealthcare || ctx.Profile.HomeLocations.Count == 0)
            return;

        await TenantSetup.Step(ctx, ctx.Clamp(at), async () =>
        {
            ctx.As(ctx.AdminKey);
            var db = ctx.TenantContext;
            var withAssignment = (await db.Assignment.AsNoTracking().Select(x => x.CandidateId).Distinct().ToListAsync()).ToHashSet();
            // Anyone with an availability record is on (or near) the bench: leave them where they are so the supply-vs-demand counts do not move.
            var benchEmails = await db.CandidateAvailability.AsNoTracking().Where(x => x.Party!.CandidateEmail != null).Select(x => x.Party!.CandidateEmail!).Distinct().ToListAsync();
            withAssignment.UnionWith(await db.Candidate.AsNoTracking().Where(x => x.Email != null && benchEmails.Contains(x.Email)).Select(x => x.Id).ToListAsync());
            var used = new HashSet<Guid>();
            var logged = new List<string>();

            foreach (var job in Placements.GroupBy(x => (x.JobTitle, x.FacilityName)))
            {
                var facilityId = ctx.FacilityIdFor(job.Key.FacilityName);
                if (facilityId == null)
                    continue;

                var applicants = (await db.Ticket.AsNoTracking()
                        .Where(x => !x.IsDeleted && x.Job!.IsOpen && x.Job.Title == job.Key.JobTitle && x.Job.FacilityId == facilityId && x.CurrentStage!.Kind == StageKindConstants.Active)
                        .Select(x => new { x.CandidateId, Email = x.Candidate!.Email })
                        .ToListAsync())
                    .Where(x => !withAssignment.Contains(x.CandidateId))
                    .OrderBy(x => x.Email ?? x.CandidateId.ToString(), StringComparer.Ordinal)
                    .ThenBy(x => x.CandidateId)
                    .DistinctBy(x => x.CandidateId)
                    .ToList();
                db.ChangeTracker.Clear();

                var next = 0;
                foreach (var place in job)
                {
                    while (next < applicants.Count && used.Contains(applicants[next].CandidateId))
                        next++;
                    if (next >= applicants.Count)
                    {
                        ctx.Logger.LogWarning("Radius: no live applicant left on {Job} for {City}", job.Key.JobTitle, place.City);
                        break;
                    }

                    var candidateId = applicants[next++].CandidateId;
                    used.Add(candidateId);
                    await ctx.Candidate.SetHomeLocation(candidateId, new SetCandidateHomeLocationModel { HomeCity = place.City, HomeState = place.State, HomePostalCode = place.Zip });

                    var origin = ZipCentroids.Shared.Find((await db.Facility.AsNoTracking().Where(x => x.Id == facilityId).Select(x => x.PostalCode).FirstAsync()));
                    var to = ZipCentroids.Shared.Find(place.Zip);
                    var miles = origin != null && to != null ? GeoMath.RoundMiles(GeoMath.DistanceMiles(origin.Value, to.Value)) : -1;
                    logged.Add($"{place.City} {place.Zip} {miles} mi ({(miles >= 0 && miles <= 50 ? "Local" : "not Local")}) -> {job.Key.JobTitle}");
                }
            }

            ctx.Logger.LogInformation("Radius: {Count} existing applicants re-homed around the 50-mile line: {Placed}", logged.Count, string.Join("; ", logged));
        });
    }
}
