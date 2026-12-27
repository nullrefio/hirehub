using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.MobileSession.Utilities;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>
/// The one definition of a job's credential checklist for a candidate, used by the candidate's application detail and by the recruiter's candidate card, so the two can never disagree. For each job it
/// reads the job's <c>JobCredentialRequirement</c> rows and the candidate's wallet (found from the email, one party per person) in two queries however many jobs there are, picks the candidate's best credential
/// of each required type and states the rule of <see cref="CredentialChecklistModel"/>. Best credential of a type: Verified, then Submitted, then Rejected, then Expired, and the newest first within the same
/// state (so a renewal under review outranks an expired original, and a rejected renewal shows its reason instead of the expired original).
/// </summary>
internal static class CredentialChecklists
{
    /// <summary>The checklist of every job that has requirements, keyed by job id (jobs without requirements are absent). <paramref name="candidateEmail"/> null or blank means a candidate with no wallet.</summary>
    public static async Task<Dictionary<Guid, CredentialChecklistModel>> Build(TenantDataContextType context, string? candidateEmail, IReadOnlyCollection<Guid> jobIds, DateOnly today)
    {
        var result = new Dictionary<Guid, CredentialChecklistModel>();
        if (jobIds.Count == 0)
            return result;

        var ids = jobIds.Distinct().ToList();
        var requirements = await context.JobCredentialRequirement.AsNoTracking()
            .Include(x => x.CredentialType)
            .Where(x => ids.Contains(x.JobId))
            .ToListAsync();
        if (requirements.Count == 0)
            return result;

        var typeIds = requirements.Select(x => x.CredentialTypeId).Distinct().ToList();
        List<TenantEntity.CandidateCredential> wallet = [];
        var partyId = string.IsNullOrWhiteSpace(candidateEmail) ? null : await MobileSessionEngine.FindCandidatePartyId(context, candidateEmail.Trim().ToLowerInvariant());
        if (partyId != null)
        {
            wallet = await context.CandidateCredential.AsNoTracking()
                .Where(x => x.PartyId == partyId && typeIds.Contains(x.CredentialTypeId))
                .ToListAsync();
        }

        var best = wallet
            .GroupBy(x => x.CredentialTypeId)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Rank(StateOf(x, today))).ThenByDescending(x => x.CreatedTimestamp).First());

        foreach (var group in requirements.GroupBy(x => x.JobId))
        {
            var items = group
                .OrderByDescending(x => x.IsRequired)
                .ThenBy(x => x.CredentialType?.SortOrder ?? int.MaxValue)
                .ThenBy(x => x.CredentialType?.Name)
                .Select(x => Item(x, best.GetValueOrDefault(x.CredentialTypeId), today))
                .ToList();
            var required = items.Where(x => x.IsRequired).ToList();
            result[group.Key] = new CredentialChecklistModel
            {
                Items = items,
                RequiredCount = required.Count,
                DoneCount = required.Count(x => x.IsDone),
                VerifiedCount = required.Count(x => x.State == CredentialChecklistStateConstants.Verified),
            };
        }

        return result;
    }

    /// <summary>The state of one credential today: a rejection stays Rejected; otherwise a passed expiry date is Expired; then Verified or Submitted.</summary>
    public static CredentialChecklistStateConstants StateOf(TenantEntity.CandidateCredential credential, DateOnly today)
    {
        if (credential.Status == CandidateCredentialStatusConstants.Rejected)
            return CredentialChecklistStateConstants.Rejected;
        if (credential.ExpiresOn != null && credential.ExpiresOn.Value < today)
            return CredentialChecklistStateConstants.Expired;

        return credential.Status == CandidateCredentialStatusConstants.Verified ? CredentialChecklistStateConstants.Verified : CredentialChecklistStateConstants.Submitted;
    }

    private static int Rank(CredentialChecklistStateConstants state) => state switch
    {
        CredentialChecklistStateConstants.Verified => 0,
        CredentialChecklistStateConstants.Submitted => 1,
        CredentialChecklistStateConstants.Rejected => 2,
        _ => 3,
    };

    private static CredentialChecklistItemModel Item(TenantEntity.JobCredentialRequirement requirement, TenantEntity.CandidateCredential? credential, DateOnly today)
    {
        var state = credential == null ? CredentialChecklistStateConstants.Missing : StateOf(credential, today);
        return new CredentialChecklistItemModel
        {
            CredentialTypeId = requirement.CredentialTypeId,
            TypeName = requirement.CredentialType?.Name ?? string.Empty,
            Category = requirement.CredentialType?.Category ?? CredentialCategoryConstants.Other,
            IsRequired = requirement.IsRequired,
            State = state,
            IsDone = state is CredentialChecklistStateConstants.Submitted or CredentialChecklistStateConstants.Verified,
            CredentialId = credential?.Id,
            ExpiresOn = credential?.ExpiresOn,
            DaysUntilExpiry = CredentialExpiry.DaysUntil(credential?.ExpiresOn, today),
            RejectionReason = state == CredentialChecklistStateConstants.Rejected ? credential!.RejectionReason : null,
        };
    }
}
