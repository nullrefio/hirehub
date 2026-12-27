using Microsoft.Extensions.Logging;
using Nullref.HireHub.Services.Core.Features.Geography.Utilities;
using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;
using Nullref.HireHub.Services.Core.Features.Notification.Services;

namespace Nullref.HireHub.Services.Core.Features.JobMatch.Services;

public interface IJobMatchDigestService
{
    /// <summary>The weekly "new jobs that match you" digest for the ambient tenant (MOBILE-APP-PLAN.md section 6.5): every candidate who has filled in their availability, has not switched the JobMatches
    /// notification off, did not get a digest in the last <see cref="JobMatchDigestService.MinDaysBetween"/> days, and has at least one fitting job (not already applied for) posted since the last
    /// digest gets one JobMatches notification with the count. Idempotent: the notification rows themselves record who was told and when, so a repeat run, a second run in a day or a restart sends
    /// nothing new. Returns how many were sent. Not exposed as a command.</summary>
    Task<int> SendDigests();

    /// <summary>The same with "now" passed in, so the clock is testable.</summary>
    Task<int> SendDigestsOn(DateTime nowUtc);
}

/// <summary>The work behind RestApi's <c>JobMatchDigestBackgroundService</c>. "New" means posted after the candidate's previous digest (or in the last 7 days for the first one), so a job is announced once.
/// A candidate with push switched off for JobMatches gets no digest at all (it exists only as a nudge); the in-app list is always live. Copy is generic: a count, no titles or places.</summary>
[ScopedLifetime]
public class JobMatchDigestService(IServiceConfiguration serviceConfiguration, INotificationEvents notificationEvents)
    : ServiceBase(serviceConfiguration), IJobMatchDigestService
{
    /// <summary>A digest is weekly: the next one is due 6.5 days after the last, so a daily run drifting by minutes never skips a week.</summary>
    public static readonly TimeSpan MinDaysBetween = TimeSpan.FromDays(6.5);

    /// <summary>How far back the first digest looks for new jobs.</summary>
    public static readonly TimeSpan FirstLookBack = TimeSpan.FromDays(7);

    private const int MaxPerRun = 1000;

    public Task<int> SendDigests() => SendDigestsOn(DateTime.UtcNow);

    public async Task<int> SendDigestsOn(DateTime nowUtc)
    {
        var recent = (await TenantContext.Notification.AsNoTracking()
                .Where(x => x.Type == NotificationTypeConstants.JobMatches && x.CreatedAt > nowUtc - FirstLookBack)
                .Select(x => new { x.PartyId, x.CreatedAt })
                .ToListAsync())
            .GroupBy(x => x.PartyId)
            .ToDictionary(x => x.Key, x => x.Max(y => y.CreatedAt));
        var muted = (await TenantContext.NotificationPreference.AsNoTracking()
                .Where(x => x.Type == NotificationTypeConstants.JobMatches && !x.PushEnabled)
                .Select(x => x.PartyId)
                .ToListAsync())
            .ToHashSet();

        var due = recent.Where(x => nowUtc - x.Value < MinDaysBetween).Select(x => x.Key).ToHashSet();
        due.UnionWith(muted);

        var rows = await TenantContext.CandidateAvailability.AsNoTracking()
            .Where(x => !due.Contains(x.PartyId))
            .OrderBy(x => x.Id)
            .Take(MaxPerRun)
            .ToListAsync();
        if (rows.Count == 0)
            return 0;

        var emails = await TenantContext.Party.AsNoTracking()
            .Where(x => x.CandidateEmail != null && rows.Select(r => r.PartyId).Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.CandidateEmail!);

        var jobs = await JobMatchFinder.LoadJobs(TenantContext);
        if (jobs.Count == 0)
            return 0;

        var today = DateOnly.FromDateTime(nowUtc);
        var localRadius = await GeoSearch.LocalRadius(TenantContext);
        var sent = 0;
        foreach (var row in rows)
        {
            if (!emails.TryGetValue(row.PartyId, out var email))
                continue;

            try
            {
                var since = recent.TryGetValue(row.PartyId, out var last) ? last : nowUtc - FirstLookBack;
                // Never tell a candidate why (Chunk 67b, D9): a Do Not Return job is left out before scoring, so it never counts toward the digest.
                var barred = await JobMatchFinder.DoNotReturnJobIds(TenantContext, email, jobs);
                var home = await JobMatchFinder.HomePointOf(TenantContext, email);
                var matches = await JobMatchFinder.Find(TenantContext, barred.Count == 0 ? jobs : jobs.Where(x => !barred.Contains(x.Id)).ToList(), row, email, today, home: home, localRadiusMiles: home == null ? null : localRadius);
                var fresh = matches.Count(x => !x.AlreadyInterested && x.PostedAt != null && x.PostedAt > since);
                if (fresh == 0)
                    continue;

                await notificationEvents.JobMatchesDigest(row.PartyId, fresh);
                sent++;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "The job-match digest for {PartyId} failed; it is retried on the next run.", row.PartyId);
                TenantContext.ChangeTracker.Clear();
            }
        }

        return sent;
    }
}
