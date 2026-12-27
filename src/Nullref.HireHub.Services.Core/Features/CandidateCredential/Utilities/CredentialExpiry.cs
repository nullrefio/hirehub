using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>The one definition of Expiring / Expired and of the reminder schedule. "Today" is the UTC date (a credential expires on a calendar date, not at a moment).</summary>
public static class CredentialExpiry
{
    /// <summary>A credential with this many days or fewer left is Expiring.</summary>
    public const int ExpiringWithinDays = 30;

    public static int? DaysUntil(DateOnly? expiresOn, DateOnly today) => expiresOn == null ? null : expiresOn.Value.DayNumber - today.DayNumber;

    public static CredentialExpiryStateConstants StateOf(DateOnly? expiresOn, DateOnly today)
    {
        var days = DaysUntil(expiresOn, today);
        return days switch
        {
            null => CredentialExpiryStateConstants.NoExpiry,
            < 0 => CredentialExpiryStateConstants.Expired,
            <= ExpiringWithinDays => CredentialExpiryStateConstants.Expiring,
            _ => CredentialExpiryStateConstants.Valid,
        };
    }

    /// <summary>The reminder threshold that is due when <paramref name="daysLeft"/> days remain: the smallest of <paramref name="reminderDays"/> that is at least <paramref name="daysLeft"/>,
    /// or null when none is (more days left than the largest threshold). A credential that expired long ago is due the 0 threshold only when it expired at most
    /// <see cref="GraceDaysAfterExpiry"/> days ago: an old expiry is not nagged about.</summary>
    public static int? DueThreshold(IReadOnlyCollection<int> reminderDays, int daysLeft)
    {
        if (daysLeft < -GraceDaysAfterExpiry)
            return null;

        int? due = null;
        foreach (var threshold in reminderDays.Where(x => x >= 0))
        {
            if (daysLeft <= threshold && (due == null || threshold < due))
                due = threshold;
        }

        return due;
    }

    public const int GraceDaysAfterExpiry = 7;
}
