using Nullref.HireHub.Geo;
using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;
using Nullref.HireHub.Services.Core.Features.JobMatch.Models;
using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;

/// <summary>Finds and ranks the jobs that fit one candidate: the shared core of the match list, the digest and the interest check.</summary>
internal static class JobMatchFinder
{
    /// <summary>How many of the newest posted jobs are scored. An agency with more open jobs than this is not expected; the cap keeps the work per request bounded.</summary>
    public const int MaxJobsScanned = 500;

    /// <summary>The jobs a candidate could be shown: open, posted to the career site, not confidential, and applied for through HireHub (a job an integration client owns is applied for on its own site).</summary>
    public static IQueryable<TenantEntity.Job> Candidates(TenantDataContextType context)
        => context.Job.AsNoTracking().Where(x => x.IsPosted && x.IsOpen && !x.IsConfidential && x.ExternalUrl == null);

    /// <summary>The live application per job of the person with this (normalized) email: the ticket whose current stage is Active or OnHold. Several candidate rows may share the email.</summary>
    public static async Task<Dictionary<Guid, Guid>> LiveApplications(TenantDataContextType context, string email, ICollection<Guid>? jobIds = null)
    {
        var rows = await context.Ticket.AsNoTracking()
            .Where(x => x.Candidate!.Email != null && x.Candidate.Email.ToLower() == email)
            .Where(x => jobIds == null || jobIds.Contains(x.JobId))
            .Where(x => x.CurrentStage!.Kind == StageKindConstants.Active || x.CurrentStage.Kind == StageKindConstants.OnHold)
            .OrderBy(x => x.CreatedTimestamp)
            .Select(x => new { x.JobId, x.Id })
            .ToListAsync();

        var result = new Dictionary<Guid, Guid>();
        foreach (var row in rows)
            result.TryAdd(row.JobId, row.Id);
        return result;
    }

    /// <summary>The ids of the given jobs the person with this e-mail may not be shown because they are Do Not Return at the job's facility or client (Chunk 67b, <see cref="DoNotReturnLookup"/>: the person is every candidate row with the e-mail).
    /// Never tell a candidate why (Chunk 67b, D9): callers drop these jobs silently, with no reason and no text, and answer an interest call like a job that is not open.
    /// A job with no facility is never in the set. Empty when the person has no active Do Not Return (one cheap read).</summary>
    public static async Task<HashSet<Guid>> DoNotReturnJobIds(TenantDataContextType context, string email, List<TenantEntity.Job> jobs)
    {
        var normalized = SubmittalDuplicateRules.NormalizeEmail(email);
        if (normalized == null || jobs.Count == 0)
            return [];

        var candidateIds = await context.Candidate.AsNoTracking()
            .Where(x => x.Email != null && x.Email.Trim().ToLower() == normalized)
            .Select(x => x.Id)
            .ToListAsync();
        var hits = (await DoNotReturnLookup.ForCandidates(context, candidateIds)).Values.SelectMany(x => x).DistinctBy(x => x.EvaluationId).ToList();
        if (hits.Count == 0)
            return [];

        var facilityIds = jobs.Where(x => x.FacilityId != null).Select(x => x.FacilityId!.Value).Distinct().ToList();
        var clientOf = facilityIds.Count == 0
            ? []
            : await context.Facility.AsNoTracking().Where(x => facilityIds.Contains(x.Id)).Select(x => new { x.Id, x.ClientId }).ToDictionaryAsync(x => x.Id, x => x.ClientId);
        return jobs
            .Where(job => hits.Any(hit => DoNotReturnLookup.Matches(hit, job.FacilityId, job.FacilityId is { } facilityId && clientOf.TryGetValue(facilityId, out var client) ? client : null)))
            .Select(x => x.Id)
            .ToHashSet();
    }

    /// <summary>The newest <see cref="MaxJobsScanned"/> jobs a candidate could be shown, with their facility (Chunk 68c: its point feeds the distance reason).</summary>
    public static Task<List<TenantEntity.Job>> LoadJobs(TenantDataContextType context)
        => Candidates(context).Include(x => x.ClientFacility).OrderByDescending(x => x.PostedAt).ThenBy(x => x.Id).Take(MaxJobsScanned).ToListAsync();

    /// <summary>Chunk 68c: the home point of the person with this (normalized) e-mail: the newest candidate row's ZIP centre (the row the app profile shows); null when it has none or the e-mail is blank. The candidate's own data only.</summary>
    public static async Task<GeoPoint?> HomePointOf(TenantDataContextType context, string? email)
    {
        var normalized = SubmittalDuplicateRules.NormalizeEmail(email);
        if (normalized == null)
            return null;
        var row = await context.Candidate.AsNoTracking()
            .Where(x => x.Email != null && x.Email.Trim().ToLower() == normalized)
            .OrderByDescending(x => x.CreatedTimestamp)
            .Select(x => new { x.HomeLatitude, x.HomeLongitude })
            .FirstOrDefaultAsync();
        return row == null ? null : GeoPoints.Of(row.HomeLatitude, row.HomeLongitude);
    }

    /// <summary>Every fitting job, best first (score, then newest posted, then id for a stable order). Jobs the candidate already has a live application for are included, flagged.</summary>
    public static async Task<List<JobMatchModel>> Find(TenantDataContextType context, TenantEntity.CandidateAvailability availability, string email, DateOnly today,
        GeoPoint? home = null, int? localRadiusMiles = null)
        => await Find(context, await LoadJobs(context), availability, email, today, null, home, localRadiusMiles);

    /// <summary><see cref="Find(TenantDataContextType, TenantEntity.CandidateAvailability, string, DateOnly)"/> over jobs loaded once by the caller (the digest scores many candidates against one load).
    /// Chunk 54c: <paramref name="refine"/> lets a caller with a different audience (the staff redeployment queue) adjust a job the rules kept: it gets the job and the rules' fit and returns the fit to use
    /// (a new score and its own reasons, for example an extra ranking term) or null to drop the job. A blank <paramref name="email"/> skips the live-application lookup (such a caller works that out itself).
    /// Chunk 68c: with the candidate's <paramref name="home"/> point (and the company's <paramref name="localRadiusMiles"/>, null = off) each job whose facility has a point (the stored one, else a lookup of its ZIP; jobs must be loaded with
    /// <c>ClientFacility</c>) gets the distance reason and ranking term of <see cref="JobMatchRules.Evaluate"/>; it only re-ranks, never drops.</summary>
    public static async Task<List<JobMatchModel>> Find(
        TenantDataContextType context, List<TenantEntity.Job> jobs, TenantEntity.CandidateAvailability availability, string email, DateOnly today,
        Func<TenantEntity.Job, JobFit, JobFit?>? refine = null, GeoPoint? home = null, int? localRadiusMiles = null)
    {
        var matches = new List<(TenantEntity.Job Job, JobFit Fit)>();
        foreach (var job in jobs)
        {
            var jobPoint = home == null || job.ClientFacility is not { } facility ? null : GeoPoints.ForFacility(facility.Latitude, facility.Longitude, facility.PostalCode, ZipCentroids.Shared);
            var fit = JobMatchRules.Evaluate(availability, job, today, home, jobPoint, localRadiusMiles);
            if (fit != null && refine != null)
                fit = refine(job, fit);
            if (fit != null)
                matches.Add((job, fit));
        }

        var applications = matches.Count == 0 || string.IsNullOrWhiteSpace(email) ? [] : await LiveApplications(context, email, matches.Select(x => x.Job.Id).ToList());

        return matches
            .OrderByDescending(x => x.Fit.Score)
            .ThenByDescending(x => x.Job.PostedAt)
            .ThenBy(x => x.Job.Id)
            .Select(x => new JobMatchModel
            {
                JobId = x.Job.Id,
                Title = x.Job.Title,
                Facility = x.Job.Facility,
                Location = x.Job.Location,
                Specialty = x.Job.Specialty,
                Shift = x.Job.Shift,
                EmploymentType = x.Job.EmploymentType,
                Summary = x.Job.Summary,
                StartDate = x.Job.StartDate,
                DurationWeeks = x.Job.DurationWeeks,
                CompensationMin = x.Job.CompensationMin,
                CompensationMax = x.Job.CompensationMax,
                CompensationCurrency = x.Job.CompensationCurrency,
                CompensationPeriod = x.Job.CompensationPeriod,
                PostedAt = x.Job.PostedAt,
                MatchReasons = x.Fit.Reasons,
                Score = x.Fit.Score,
                AlreadyInterested = applications.ContainsKey(x.Job.Id),
                ApplicationId = applications.TryGetValue(x.Job.Id, out var ticketId) ? ticketId : null,
            })
            .ToList();
    }
}
