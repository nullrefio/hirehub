using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Authorization.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.Job.Utilities;
using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

public interface ILicenceReachService
{
    /// <summary>Who could be sent to this job by licence: licensed now, compact privilege, expired but renewable, would need a new licence. Over the candidates (with an e-mail) whose specialty matches the job's: by their availability
    /// specialties or the specialty of a job they have a ticket on that the caller may see; everyone with an e-mail when the job has no specialty. 404 for an unknown job and for a confidential job the caller cannot see. A job whose location
    /// has no US state gets a message and no buckets. The gate (ViewKanbanBoard on the job and ViewCandidates) is the controller's.</summary>
    [QueryMethod]
    Task<LicenceReachModel> GetForJob(Guid jobId);
}

/// <summary>
/// Chunk 66b: licence reach on a job. The licence map of every person in the pool (<see cref="LicenceStateEngine.ForCandidates"/>, once) read at the job's state by <see cref="LicenceReachRules"/>; a fixed number of queries whatever the data.
/// Counts are people (one per e-mail); each person is shown through their first candidate record (last name, first name, id). Names are returned, so this is an operational list, not analytics: no small-N rule, and no document, number or file is read.
/// </summary>
[ScopedLifetime]
public class LicenceReachService(IServiceConfiguration serviceConfiguration, IJobAuthorizationService jobAuthorizationService) : ServiceBase(serviceConfiguration), ILicenceReachService
{
    /// <summary>"Today" (UTC); virtual so a test can fix the clock.</summary>
    protected virtual DateOnly Today() => CredentialMapping.TodayUtc();

    public async Task<LicenceReachModel> GetForJob(Guid jobId)
    {
        var userId = UserContextService.UserId;
        var job = await TenantContext.Job.AsNoTracking()
            .Where(x => x.Id == jobId)
            .Select(x => new { x.Id, x.Specialty, x.Location, x.IsConfidential })
            .FirstOrDefaultAsync();

        // A confidential job the caller cannot see is a 404: its existence is itself hidden (the job summary's rule).
        if (job != null && job.IsConfidential && !await jobAuthorizationService.CanViewConfidentialJob(userId, job.Id))
            job = null;
        job.ThrowIfNotFound(nameof(GetForJob));

        var today = Today();
        var specialty = string.IsNullOrWhiteSpace(job!.Specialty) ? null : job.Specialty.Trim();
        var model = new LicenceReachModel { JobId = job.Id, Specialty = specialty, AsOf = today };

        var state = JobLocationState.Parse(job.Location);
        if (state == null)
        {
            model.Message = LicenceReachRules.NoStateMessage;
            return model;
        }

        model.JobState = state;

        // The pool: a candidate record per person (the first by last name, first name, id).
        var records = await PoolRecords(userId, specialty);
        var people = records
            .GroupBy(x => x.Email)
            .Select(g => g.OrderBy(x => x.LastName, StringComparer.Ordinal).ThenBy(x => x.FirstName, StringComparer.Ordinal).ThenBy(x => x.Id).First())
            .ToList();

        var maps = await LicenceStateEngine.ForCandidates(TenantContext, people.Select(x => x.Id).ToList(), today);

        var onJobEmails = (await TenantContext.Ticket.AsNoTracking()
                .Where(x => x.JobId == jobId && x.Candidate!.Email != null)
                .Select(x => x.Candidate!.Email!)
                .ToListAsync())
            .Select(Normalize)
            .ToHashSet(StringComparer.Ordinal);

        var rows = people.Select(person =>
        {
            var entry = maps.TryGetValue(person.Id, out var map) ? map.FirstOrDefault(x => x.State == state) : null;
            return (Person: person, Entry: entry, Bucket: LicenceReachRules.Bucket(entry));
        }).ToList();

        foreach (var bucket in Enum.GetValues<LicenceReachBucketConstants>())
        {
            var inBucket = rows.Where(x => x.Bucket == bucket)
                .OrderByDescending(x => LicenceReachRules.SortExpiry(x.Entry))
                .ThenBy(x => $"{x.Person.FirstName} {x.Person.LastName}".Trim(), StringComparer.Ordinal)
                .ThenBy(x => x.Person.Id)
                .ToList();

            model.Buckets.Add(new LicenceReachBucketModel
            {
                Bucket = bucket,
                Count = inBucket.Count,
                Truncated = inBucket.Count > LicenceReachRules.MaxPerBucket,
                Candidates = inBucket.Take(LicenceReachRules.MaxPerBucket).Select(x => new LicenceReachCandidateModel
                {
                    CandidateId = x.Person.Id,
                    Name = $"{x.Person.FirstName} {x.Person.LastName}".Trim(),
                    Bucket = bucket,
                    Reason = LicenceReachRules.Reason(state, x.Entry, today),
                    ExpiresOn = x.Entry?.ExpiresOn,
                    CompactKey = x.Entry?.CompactKey,
                    AlreadyOnJob = onJobEmails.Contains(x.Person.Email),
                }).ToList(),
            });
        }

        model.Total = rows.Count;

        // Provenance: only the compacts that stand behind somebody's entry for this state.
        var touched = rows.Select(x => x.Entry?.CompactKey).Where(x => x != null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        model.Compacts = LicensureCompactCatalog.All.Where(x => touched.Contains(x.Key)).Select(LicensureCompactCatalog.ToModel).ToList();
        return model;
    }

    private sealed record Record(Guid Id, string Email, string FirstName, string LastName);

    /// <summary>Candidate records (with an e-mail) of the pool: all of them when the job has no specialty, else those of a person whose availability specialties or visible ticket jobs match it.</summary>
    private async Task<List<Record>> PoolRecords(Guid userId, string? specialty)
    {
        List<string>? emails = null;
        if (specialty != null)
        {
            var availability = await TenantContext.CandidateAvailability.AsNoTracking()
                .Where(x => x.Party!.CandidateEmail != null)
                .Select(x => new { Email = x.Party!.CandidateEmail!, x.Specialties })
                .ToListAsync();
            var matching = availability
                .Where(x => x.Specialties.Any(s => JobMatchRules.SpecialtyMatches(s, specialty)))
                .Select(x => Normalize(x.Email))
                .ToHashSet(StringComparer.Ordinal);

            // The specialty of a job they have a ticket on, for the jobs the caller may see (the analytics rule: a confidential job only with a tenant-wide grant or one on that job).
            var tickets = TenantContext.Ticket.AsNoTracking().Where(x => x.Candidate!.Email != null && x.Job!.Specialty != null);
            if (!await jobAuthorizationService.HasTenantWidePermission(userId, PermissionConstants.ViewConfidentialJobs))
            {
                var granted = await jobAuthorizationService.GetJobIdsWithActorGrant(userId);
                tickets = tickets.Where(x => !x.Job!.IsConfidential || granted.Contains(x.JobId));
            }

            var ticketRows = await tickets.Select(x => new { Email = x.Candidate!.Email!, JobSpecialty = x.Job!.Specialty! }).Distinct().ToListAsync();
            foreach (var row in ticketRows.Where(x => JobMatchRules.SpecialtyMatches(x.JobSpecialty, specialty)))
                matching.Add(Normalize(row.Email));

            if (matching.Count == 0)
                return [];

            emails = matching.ToList();
        }

        var candidates = TenantContext.Candidate.AsNoTracking().Where(x => x.Email != null);
        if (emails != null)
            candidates = candidates.Where(x => emails.Contains(x.Email!.ToLower()));

        var rows = await candidates.Select(x => new { x.Id, x.Email, x.FirstName, x.LastName }).ToListAsync();
        return rows
            .Where(x => !string.IsNullOrWhiteSpace(x.Email))
            .Select(x => new Record(x.Id, Normalize(x.Email!), x.FirstName, x.LastName))
            .ToList();
    }

    /// <summary>The wallet owner key: the trimmed lower-case e-mail.</summary>
    private static string Normalize(string email) => email.Trim().ToLowerInvariant();
}
