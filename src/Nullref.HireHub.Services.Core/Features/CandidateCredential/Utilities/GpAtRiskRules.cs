using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>
/// The rules of "GP at risk" on the credential expiry radar (Chunk 64b), pure so they are testable without a database. A radar row puts gross profit at risk when its credential expires <b>before the last day</b> of a live
/// (Scheduled or Active) assignment of that person (valid through the expiry day, so an expiry on the last day is fine), the credential's type is <b>required</b> by that assignment's job (the readiness verdict for the type is
/// ExpiresBeforeEnd or Expired, judged with <c>EndsOn</c> = the last day), and, for a licence, the assignment's state is not covered by another licence on the person's map (a compact/NLC licence valid through the end).
/// An unknown state counts as at risk: cover cannot be shown. The value is the spread from the day after the expiry (or today, when that has passed) to the last day. A person's assignment is counted once in a total,
/// from its earliest at-risk expiry. It is an estimate from guaranteed hours and the rates on record, like every other money figure (<see cref="Analytics.Utilities.SpreadRules"/>).
/// </summary>
public static class GpAtRiskRules
{
    /// <summary>True when the assignment's state is covered by a licence on the map through <paramref name="end"/>, so an expiring licence does not stop the work. Only a licence-category credential can be covered; no state is never covered.</summary>
    public static bool IsCoveredElsewhere(CredentialCategoryConstants category, string? state, IEnumerable<LicenceStateModel> map, DateOnly end)
        => category == CredentialCategoryConstants.License
            && !string.IsNullOrWhiteSpace(state)
            && RedeploymentRules.LicenceStates(map, end).Contains(state.Trim());

    /// <summary>The first day the assignment can no longer be worked on this credential: the day after it expires, or today when that day has passed.</summary>
    public static DateOnly RiskFrom(DateOnly expiresOn, DateOnly today)
    {
        var next = expiresOn.AddDays(1);
        return next > today ? next : today;
    }

    /// <summary>True when the verdict reason is one that stops the work before the end: the credential expires before the last day, or has expired.</summary>
    public static bool IsRiskReason(CredentialReadinessReasonConstants? reason)
        => reason is CredentialReadinessReasonConstants.ExpiresBeforeEnd or CredentialReadinessReasonConstants.Expired;

    /// <summary>The sum over assignments, each counted once from its earliest at-risk day (the one with the most weeks left, so the largest value).</summary>
    public static decimal TotalOncePerAssignment(IEnumerable<(Guid AssignmentId, DateOnly RiskFrom, decimal Value)> entries)
        => entries
            .GroupBy(x => x.AssignmentId)
            .Sum(g => g.OrderBy(x => x.RiskFrom).First().Value);
}
