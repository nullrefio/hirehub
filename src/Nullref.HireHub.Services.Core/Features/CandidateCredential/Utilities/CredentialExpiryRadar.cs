using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>
/// Chunk 53b: the pure rules of the expiry radar, so the week edges and the stacking are testable without a database. "Today" is the UTC date and every date is a
/// <see cref="DateOnly"/>: a credential expires on a calendar day, so no time zone enters. Weeks are counted from today (week 0 is today to today + 6), not from a calendar Monday,
/// so 13 weeks are exactly 91 days and "days=90" fills them with nothing left over.
/// </summary>
public static class CredentialExpiryRadar
{
    public const int DefaultDays = 90;

    public const int MinDays = 7;

    public const int MaxDays = 182;

    /// <summary>An expired credential older than this many days is not on the radar (it is not "recent news"; the readiness checks still catch it).</summary>
    public const int ExpiredLookbackDays = 90;

    /// <summary>The number of weekly buckets for a horizon of <paramref name="days"/> days: rounded up to whole weeks, between 1 and 26.</summary>
    public static int WeekCount(int days) => (Math.Clamp(days, MinDays, MaxDays) + 6) / 7;

    /// <summary>The last day the radar covers: the end of the last week.</summary>
    public static DateOnly LastDay(DateOnly today, int weekCount) => today.AddDays(weekCount * 7 - 1);

    /// <summary>The first day an expired credential still shows.</summary>
    public static DateOnly FirstExpiredDay(DateOnly today) => today.AddDays(-ExpiredLookbackDays);

    /// <summary>Which week an expiry date falls in: null for a date before today (already expired) or after the last week, otherwise 0 for today to today + 6, 1 for the next seven days, and so on.</summary>
    public static int? WeekIndex(DateOnly expiresOn, DateOnly today, int weekCount)
    {
        var days = expiresOn.DayNumber - today.DayNumber;
        if (days < 0 || days >= weekCount * 7)
            return null;

        return days / 7;
    }

    public static CredentialRadarGroupConstants GroupOf(CredentialCategoryConstants category) => category switch
    {
        CredentialCategoryConstants.License => CredentialRadarGroupConstants.Licence,
        CredentialCategoryConstants.Certification => CredentialRadarGroupConstants.LifeSupport,
        CredentialCategoryConstants.Health => CredentialRadarGroupConstants.Health,
        _ => CredentialRadarGroupConstants.Other,
    };

    /// <summary>Adds one credential to a counts block.</summary>
    public static void Add(CredentialExpiryCountsModel counts, CredentialRadarGroupConstants group)
    {
        switch (group)
        {
            case CredentialRadarGroupConstants.Licence: counts.Licence++; break;
            case CredentialRadarGroupConstants.LifeSupport: counts.LifeSupport++; break;
            case CredentialRadarGroupConstants.Health: counts.Health++; break;
            default: counts.Other++; break;
        }

        counts.Total++;
    }

    /// <summary>The weekly buckets (all of them, empty weeks included) and the already-expired band for the given rows. Rows outside the horizon are ignored.</summary>
    public static (List<CredentialExpiryWeekModel> Weeks, CredentialExpiryCountsModel Expired) Bucket(
        IEnumerable<(DateOnly ExpiresOn, CredentialRadarGroupConstants Group)> credentials, DateOnly today, int weekCount)
    {
        var weeks = Enumerable.Range(0, weekCount)
            .Select(i => new CredentialExpiryWeekModel
            {
                Index = i,
                StartsOn = today.AddDays(i * 7),
                EndsOn = today.AddDays(i * 7 + 6),
                IsCurrentWeek = i == 0,
            })
            .ToList();
        var expired = new CredentialExpiryCountsModel();

        foreach (var (expiresOn, group) in credentials)
        {
            if (expiresOn < today)
            {
                if (expiresOn >= FirstExpiredDay(today))
                    Add(expired, group);
                continue;
            }

            if (WeekIndex(expiresOn, today, weekCount) is { } week)
                Add(weeks[week].Counts, group);
        }

        return (weeks, expired);
    }
}
