using Nullref.HireHub.Services.Core.Features.Referral.Models;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Referral.Utilities;

/// <summary>The referral rows of the recruiter's candidate card.</summary>
internal static class ReferralCardRows
{
    /// <summary>Generic label for a referrer who has no candidate profile row in this tenant.</summary>
    public const string UnknownReferrer = "A candidate";

    /// <summary>The referrals behind the given tickets, newest first. The referrer's name is the name on their own candidate profile (matched by email, newest row); a referral whose application has been hired is shown Hired even
    /// before the background sweep recorded it.</summary>
    public static async Task<List<RecruiterReferralModel>> Build(TenantDataContextType context, ICollection<Guid> ticketIds, IReadOnlyDictionary<Guid, string> jobTitles)
    {
        if (ticketIds.Count == 0)
            return [];

        var rows = await context.Referral.AsNoTracking()
            .Where(x => x.TicketId != null && ticketIds.Contains(x.TicketId.Value))
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new
            {
                TicketId = x.TicketId!.Value,
                x.Status,
                ReferrerEmail = x.ReferrerParty!.CandidateEmail,
                Hired = x.Ticket!.CurrentStage!.Kind == StageKindConstants.Hired,
            })
            .ToListAsync();
        if (rows.Count == 0)
            return [];

        var emails = rows.Select(x => x.ReferrerEmail).Where(x => x != null).Select(x => x!.ToLower()).Distinct().ToList();
        var names = new Dictionary<string, string>();
        if (emails.Count > 0)
        {
            var candidates = await context.Candidate.AsNoTracking()
                .Where(x => x.Email != null && emails.Contains(x.Email.ToLower()))
                .OrderByDescending(x => x.CreatedTimestamp)
                .Select(x => new { Email = x.Email!.ToLower(), x.FirstName, x.LastName })
                .ToListAsync();
            foreach (var candidate in candidates)
                names.TryAdd(candidate.Email, $"{candidate.FirstName} {candidate.LastName}".Trim());
        }

        return rows.Select(x => new RecruiterReferralModel
        {
            TicketId = x.TicketId,
            JobTitle = jobTitles.GetValueOrDefault(x.TicketId, string.Empty),
            ReferrerName = x.ReferrerEmail != null && names.TryGetValue(x.ReferrerEmail.ToLower(), out var name) && name.Length > 0 ? name : UnknownReferrer,
            Status = x.Status == ReferralStatusConstants.Applied && x.Hired ? ReferralStatusConstants.Hired : x.Status,
        }).ToList();
    }
}
