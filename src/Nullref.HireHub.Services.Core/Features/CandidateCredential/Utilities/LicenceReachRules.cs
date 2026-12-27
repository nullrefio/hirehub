using System.Globalization;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>
/// Chunk 66b: the pure rules of licence reach. For a job in state S and one person's resolved licence entry for S (<see cref="LicenceStateRules.Resolve"/>): a valid single-state licence is <c>LicensedNow</c>; a valid compact licence or
/// compact privilege is <c>CompactPrivilege</c>; an expired entry of any kind is <c>ExpiredRenewable</c>; no entry is <c>NeedsNewLicence</c>. Exactly one bucket each.
/// </summary>
public static class LicenceReachRules
{
    public const int MaxPerBucket = 100;

    public const string NoStateMessage = "This job's location has no US state, so licence reach can't be worked out.";

    public static LicenceReachBucketConstants Bucket(LicenceStateModel? entryForState)
    {
        if (entryForState == null)
            return LicenceReachBucketConstants.NeedsNewLicence;
        if (entryForState.Status == LicenceStatusConstants.Expired)
            return LicenceReachBucketConstants.ExpiredRenewable;
        return entryForState.Kind == LicenceKindConstants.Single ? LicenceReachBucketConstants.LicensedNow : LicenceReachBucketConstants.CompactPrivilege;
    }

    /// <summary>The one line saying why the person is in their bucket.</summary>
    public static string Reason(string state, LicenceStateModel? entryForState, DateOnly today)
    {
        if (entryForState == null)
            return $"No licence for {state} on file";

        var name = USStates.NameOf(state);
        string text;
        if (entryForState.Status == LicenceStatusConstants.Expired)
        {
            var days = entryForState.ExpiresOn is { } on ? today.DayNumber - on.DayNumber : 0;
            var holder = entryForState.Kind switch
            {
                LicenceKindConstants.Single => $"{name} licence",
                LicenceKindConstants.Compact => $"Compact (NLC) licence for {state}",
                _ => $"{CompactName(entryForState)} for {state}",
            };
            text = days <= 0 ? $"{holder} expired" : $"{holder} expired {days} day{(days == 1 ? string.Empty : "s")} ago";
        }
        else
        {
            var until = entryForState.ExpiresOn is { } on
                ? $"valid until {on.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}"
                : "does not expire";
            text = entryForState.Kind switch
            {
                LicenceKindConstants.Single => $"{name} licence, {until}",
                LicenceKindConstants.Compact => $"Compact (NLC) licence covers {state}, {until}",
                _ => $"{CompactName(entryForState)} for {state}, {until}",
            };
        }

        return entryForState.Warning == null ? text : $"{text}. {entryForState.Warning}";
    }

    /// <summary>The order inside a bucket: the cover that lasts longest first (one that never expires first), then the name.</summary>
    public static DateOnly SortExpiry(LicenceStateModel? entryForState) => entryForState?.ExpiresOn ?? DateOnly.MaxValue;

    private static string CompactName(LicenceStateModel entry)
        => LicensureCompactCatalog.ByKey(entry.CompactKey)?.Name is { } name ? $"{name} privilege" : "Compact privilege";
}
