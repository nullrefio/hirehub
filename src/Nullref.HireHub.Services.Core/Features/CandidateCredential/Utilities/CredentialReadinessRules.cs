using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>What the readiness rule reads from one wallet credential. A pure value, so the rule is testable without a database.</summary>
public sealed record ReadinessCredential(CandidateCredentialStatusConstants Status, DateOnly? ExpiresOn);

/// <summary>The verdict for one requirement: <see cref="Reason"/> is null when it is ready; <see cref="ExpiresOn"/> is the expiry of the credential the verdict rests on.</summary>
public sealed record ReadinessVerdict(CredentialReadinessReasonConstants? Reason, DateOnly? ExpiresOn);

/// <summary>
/// The one definition of "ready" for a required credential (Chunk 53a, PLACEMENT-INSIGHTS-PLAN.md). A credential makes a requirement ready when it is Verified,
/// has not expired on <c>checkDate</c> (the job's start date when that is still ahead, otherwise today) and, when the job has a duration, does not expire before
/// the job ends (<c>checkDate</c> plus the duration). A Rejected credential counts as no credential: the candidate must upload it again.
/// With several credentials of one type the one closest to ready decides the reason, in this order: Unverified (verifying it may be all that is left), ExpiresBeforeEnd,
/// Expired, Missing. Unlike the candidate checklist (<see cref="CredentialChecklists"/>), where an uploaded document ticks the line, readiness needs staff verification.
/// </summary>
public static class CredentialReadinessRules
{
    /// <summary>The day credentials must be valid on: the job's start date when it is today or later, otherwise today (a job that has already started needs a credential that is valid now).</summary>
    public static DateOnly CheckDate(DateTime? jobStartDate, DateOnly today)
    {
        if (jobStartDate is not { } start)
            return today;

        var startDay = DateOnly.FromDateTime(start);
        return startDay > today ? startDay : today;
    }

    /// <summary>The day the job ends: <paramref name="checkDate"/> plus the duration in weeks; null when the job has no (or a non-positive) duration.</summary>
    public static DateOnly? JobEnd(DateOnly checkDate, int? durationWeeks)
        => durationWeeks is > 0 ? checkDate.AddDays(durationWeeks.Value * 7) : null;

    /// <summary>The verdict for one requirement given every credential of that type the candidate holds (empty means none).</summary>
    public static ReadinessVerdict Evaluate(IEnumerable<ReadinessCredential> credentials, DateOnly checkDate, DateOnly? jobEnd)
    {
        var best = new ReadinessVerdict(CredentialReadinessReasonConstants.Missing, null);
        foreach (var credential in credentials)
        {
            if (credential.Status == CandidateCredentialStatusConstants.Rejected)
                continue;

            CredentialReadinessReasonConstants? reason;
            if (credential.ExpiresOn != null && credential.ExpiresOn.Value < checkDate)
                reason = CredentialReadinessReasonConstants.Expired;
            else if (credential.Status != CandidateCredentialStatusConstants.Verified)
                reason = CredentialReadinessReasonConstants.Unverified;
            else if (jobEnd != null && credential.ExpiresOn != null && credential.ExpiresOn.Value < jobEnd.Value)
                reason = CredentialReadinessReasonConstants.ExpiresBeforeEnd;
            else
                return new ReadinessVerdict(null, credential.ExpiresOn);

            if (Rank(reason) < Rank(best.Reason))
                best = new ReadinessVerdict(reason, credential.ExpiresOn);
        }

        return best;
    }

    /// <summary>The reason in a few plain words, for messages ("missing", "expired", "not yet verified", "expires before the job ends").</summary>
    public static string ReasonText(CredentialReadinessReasonConstants reason) => reason switch
    {
        CredentialReadinessReasonConstants.Missing => "missing",
        CredentialReadinessReasonConstants.Expired => "expired",
        CredentialReadinessReasonConstants.Unverified => "not yet verified",
        CredentialReadinessReasonConstants.ExpiresBeforeEnd => "expires before the job ends",
        _ => reason.ToString(),
    };

    /// <summary>"BLS (missing), TB test (expired)": the missing items for a message.</summary>
    public static string Describe(IEnumerable<CredentialReadinessMissingModel> missing)
        => string.Join(", ", missing.Select(x => $"{x.Name} ({ReasonText(x.Reason)})"));

    /// <summary>Lower is closer to ready.</summary>
    private static int Rank(CredentialReadinessReasonConstants? reason) => reason switch
    {
        CredentialReadinessReasonConstants.Unverified => 0,
        CredentialReadinessReasonConstants.ExpiresBeforeEnd => 1,
        CredentialReadinessReasonConstants.Expired => 2,
        _ => 3,
    };
}
