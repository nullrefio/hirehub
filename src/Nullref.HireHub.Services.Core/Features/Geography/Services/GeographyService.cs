using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.Geography.Models;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Geography.Services;

public interface IGeographyService
{
    /// <summary>How far the ticket's candidate lives from the ticket's job facility (Chunk 68a): whole straight-line miles between the two ZIP centres, or the reason there is no number
    /// (no home ZIP, home ZIP not recognised, no facility, facility ZIP missing or not recognised). 404 for an unknown ticket. The ViewCandidates gate is the controller's (job scoped). Read only.</summary>
    [QueryMethod]
    Task<TicketDistanceModel> GetTicketDistance(Guid ticketId);

    /// <summary>Chunk 68c: the candidates whose home ZIP centre is within <paramref name="withinMiles"/> (25, 50, 100 or 250; 422 otherwise) of the job's facility, nearest 25 plus the count of everyone within and the count of candidates with no ZIP.
    /// 404 for an unknown job, or a confidential one the caller may not see (<c>ViewConfidentialJobs</c> or a job grant). A job with no facility, or a facility with no recognised ZIP, answers with the reason and no candidates. No money. The ViewCandidates gate
    /// is the controller's (tenant wide). Read only.</summary>
    [QueryMethod]
    Task<NearbyCandidatesModel> GetNearbyCandidates(Guid jobId, int withinMiles);
}

[ScopedLifetime]
public class GeographyService(IServiceConfiguration serviceConfiguration, IZipCentroids centroids, IJobAuthorizationService jobAuthorizationService)
    : ServiceBase(serviceConfiguration), IGeographyService
{
    /// <summary>The radius choices of the nearby-candidates chips.</summary>
    public static readonly int[] NearbyRadii = [25, 50, 100, 250];

    /// <summary>How many candidates the nearby list shows.</summary>
    public const int NearbyListSize = 25;

    public async Task<TicketDistanceModel> GetTicketDistance(Guid ticketId)
    {
        var row = await TenantContext.Ticket.AsNoTracking()
            .Where(x => x.Id == ticketId)
            .Select(x => new
            {
                x.JobId,
                HomeCity = x.Candidate!.HomeCity,
                HomeState = x.Candidate.HomeState,
                HomeZip = x.Candidate.HomePostalCode,
                HomeLat = x.Candidate.HomeLatitude,
                HomeLon = x.Candidate.HomeLongitude,
                FacilityId = x.Job!.FacilityId,
                FacilityName = x.Job.ClientFacility != null ? x.Job.ClientFacility.Name : null,
                FacilityZip = x.Job.ClientFacility != null ? x.Job.ClientFacility.PostalCode : null,
                FacilityLat = x.Job.ClientFacility != null ? x.Job.ClientFacility.Latitude : null,
                FacilityLon = x.Job.ClientFacility != null ? x.Job.ClientFacility.Longitude : null,
            })
            .FirstOrDefaultAsync()
            .ThrowIfNotFoundAsync(nameof(GetTicketDistance));

        var home = GeoPoints.Of(row.HomeLat, row.HomeLon);
        var facility = row.FacilityId == null ? null : GeoPoints.ForFacility(row.FacilityLat, row.FacilityLon, row.FacilityZip, centroids);

        var model = new TicketDistanceModel { FacilityName = row.FacilityName, HomeCity = row.HomeCity, HomeState = row.HomeState };
        if (string.IsNullOrWhiteSpace(row.HomeZip))
            model.Status = TicketDistanceStatusConstants.NoCandidateZip;
        else if (home == null)
            model.Status = TicketDistanceStatusConstants.CandidateZipUnknown;
        else if (row.FacilityId == null)
            model.Status = TicketDistanceStatusConstants.NoFacility;
        else if (facility == null)
            model.Status = TicketDistanceStatusConstants.FacilityZipUnknown;
        else
        {
            model.Status = TicketDistanceStatusConstants.Known;
            model.Miles = GeoPoints.Miles(home.Value, facility.Value);

            // Chunk 68c: the Local flag. Off (null radius) gives no flag at all, never "not local".
            var radius = await GeoSearch.LocalRadius(TenantContext);
            if (radius != null)
            {
                model.LocalRadiusMiles = radius;
                model.IsLocal = GeoSearch.IsLocal(model.Miles.Value, radius);
            }
        }

        return model;
    }

    public async Task<NearbyCandidatesModel> GetNearbyCandidates(Guid jobId, int withinMiles)
    {
        if (!NearbyRadii.Contains(withinMiles))
            throw new RequestValidationException(nameof(withinMiles), $"withinMiles must be one of {string.Join(", ", NearbyRadii)}.");

        var job = await TenantContext.Job.AsNoTracking()
            .Where(x => x.Id == jobId)
            .Select(x => new
            {
                x.IsConfidential,
                x.FacilityId,
                FacilityName = x.ClientFacility != null ? x.ClientFacility.Name : null,
                FacilityZip = x.ClientFacility != null ? x.ClientFacility.PostalCode : null,
                FacilityLat = x.ClientFacility != null ? x.ClientFacility.Latitude : null,
                FacilityLon = x.ClientFacility != null ? x.ClientFacility.Longitude : null,
            })
            .FirstOrDefaultAsync()
            .ThrowIfNotFoundAsync(nameof(GetNearbyCandidates));

        // A confidential job the caller may not see is a 404, so its existence is not confirmed (the AnalyticsService.LoadAccessibleJob rule).
        if (job.IsConfidential)
        {
            var userId = UserContextService.UserId;
            var allowed = await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs)
                || (await jobAuthorizationService.GetJobIdsWithActorGrant(userId)).Contains(jobId);
            if (!allowed)
                throw new EntityNotFoundException(nameof(GetNearbyCandidates));
        }

        var radius = await GeoSearch.LocalRadius(TenantContext);
        var model = new NearbyCandidatesModel
        {
            FacilityName = job.FacilityName,
            WithinMiles = withinMiles,
            LocalRadiusMiles = radius,
            NoLocationCount = await TenantContext.Candidate.AsNoTracking().CountAsync(x => x.HomeLatitude == null || x.HomeLongitude == null),
        };

        var origin = job.FacilityId == null ? null : GeoPoints.ForFacility(job.FacilityLat, job.FacilityLon, job.FacilityZip, centroids);
        if (job.FacilityId == null)
        {
            model.OriginStatus = NearbyOriginStatusConstants.NoFacility;
            return model;
        }

        if (origin == null)
        {
            model.OriginStatus = NearbyOriginStatusConstants.FacilityZipUnknown;
            return model;
        }

        model.OriginStatus = NearbyOriginStatusConstants.Known;
        model.FacilityLatitude = origin.Value.Latitude;
        model.FacilityLongitude = origin.Value.Longitude;

        var within = await GeoSearch.CandidatesWithin(TenantContext, origin.Value, withinMiles);
        model.TotalWithin = within.Count;
        if (within.Count == 0)
            return model;

        // The nearest 25, ties at the cutoff broken by name: read the names of everyone as near as the 25th, then sort and cut.
        var cutoff = within.Count <= NearbyListSize ? within[^1].Miles : within[NearbyListSize - 1].Miles;
        var shortlist = within.Where(x => x.Miles <= cutoff).ToDictionary(x => x.Id);
        var shortlistIds = shortlist.Keys.ToList();
        var people = await TenantContext.Candidate.AsNoTracking()
            .Where(x => shortlistIds.Contains(x.Id))
            .Select(x => new { x.Id, x.FirstName, x.LastName, x.HomeCity, x.HomeState })
            .ToListAsync();
        var top = people
            .OrderBy(x => shortlist[x.Id].Miles)
            .ThenBy(x => x.LastName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.FirstName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Id)
            .Take(NearbyListSize)
            .ToList();

        var topIds = top.Select(x => x.Id).ToList();
        var applied = (await TenantContext.Ticket.AsNoTracking()
                .Where(x => x.JobId == jobId && topIds.Contains(x.CandidateId))
                .Select(x => x.CandidateId)
                .Distinct()
                .ToListAsync())
            .ToHashSet();

        model.Items = top.Select(x => new NearbyCandidateModel
        {
            CandidateId = x.Id,
            Name = $"{x.FirstName} {x.LastName}".Trim(),
            HomeCity = x.HomeCity,
            HomeState = x.HomeState,
            Miles = shortlist[x.Id].Miles,
            IsLocal = GeoSearch.IsLocal(shortlist[x.Id].Miles, radius),
            HasLiveApplication = applied.Contains(x.Id),
            Latitude = shortlist[x.Id].Point.Latitude,
            Longitude = shortlist[x.Id].Point.Longitude,
        }).ToList();

        return model;
    }
}
