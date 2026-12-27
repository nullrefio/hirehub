using System.Globalization;
using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

/// <summary>
/// The rules of "clear to start" (Chunk 64b), pure so they are testable without a database. A scheduled assignment (no stored status, start date after today) that starts within the look-ahead is listed when its job requires
/// at least one credential and the clinician's wallet does not make every required one ready through the assignment's last day (<see cref="CandidateCredential.Utilities.ReadinessTicket.EndsOn"/>): missing, expired, not yet
/// verified, or expiring before the end. Today is not in the window (an assignment that starts today is Active, and the board's readiness pill covers it); the last day of the look-ahead is.
/// </summary>
public static class ClearToStartRules
{
    public const int DefaultDays = 14;
    public const int MinDays = 1;
    public const int MaxDays = 60;

    /// <summary>The most rows the endpoint returns.</summary>
    public const int MaxRows = 200;

    /// <summary>The look-ahead to use: 1 to 60 days. Anything else is a 422 <c>invalid_days</c>, never a silent clamp.</summary>
    public static int ValidateDays(int days)
    {
        if (days is < MinDays or > MaxDays)
            throw new CodedUnprocessableException("invalid_days", $"The look-ahead is between {MinDays} and {MaxDays} days.");

        return days;
    }

    /// <summary>True when the assignment starts inside the window: after <paramref name="today"/> and no later than today plus <paramref name="days"/>.</summary>
    public static bool IsInWindow(DateOnly startDate, DateOnly today, int days) => startDate > today && startDate <= today.AddDays(days);

    /// <summary>True when the job requires something and not all of it is ready.</summary>
    public static bool IsNotClear(int required, int satisfied) => required > 0 && satisfied < required;

    /// <summary>"Starts in 5 days; missing BLS (+1 more)": the first item that is not ready, in the readiness order, and how many more there are.</summary>
    public static string Detail(int daysToStart, IReadOnlyList<CredentialReadinessMissingModel> missing)
    {
        var when = daysToStart == 1 ? "Starts in 1 day" : $"Starts in {daysToStart.ToString(CultureInfo.InvariantCulture)} days";
        if (missing.Count == 0)
            return when;

        var first = missing[0];
        var what = first.Reason switch
        {
            CredentialReadinessReasonConstants.Missing => $"missing {first.Name}",
            CredentialReadinessReasonConstants.Expired => $"{first.Name} expired",
            CredentialReadinessReasonConstants.Unverified => $"{first.Name} not yet verified",
            _ => $"{first.Name} expires before the end",
        };
        return missing.Count > 1 ? $"{when}; {what} (+{(missing.Count - 1).ToString(CultureInfo.InvariantCulture)} more)" : $"{when}; {what}";
    }
}
