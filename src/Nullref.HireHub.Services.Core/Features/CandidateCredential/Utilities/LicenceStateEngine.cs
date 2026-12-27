using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>
/// Chunk 53c: the database reads behind the licence map, on top of the pure <see cref="LicenceStateRules"/>. It takes the context rather than being a service so the ticket filter, the
/// candidate list and the redeployment queue can use the very same code without a new constructor dependency (like <see cref="CredentialReadinessEngine"/>). It does no permission check:
/// the caller has already established that the viewer may see these candidates. It reads no document, number or file.
///
/// The wallet belongs to a person keyed by the candidate's email (MOBILE-APP-PLAN.md decision D4), so a candidate with no email has no licences. Only <b>Verified</b> credentials whose type is in
/// the licence category count. Two queries for a batch of candidates; the reverse lookup ("who is licensed in TX?") reads every Verified, unexpired licence of the tenant once, which is a few
/// columns per row, and then the candidates whose email matches.
/// </summary>
public static class LicenceStateEngine
{
    /// <summary>Each candidate's licence map on <paramref name="today"/>; every id asked about is present (an empty list for no licences or no email).</summary>
    public static async Task<Dictionary<Guid, List<LicenceStateModel>>> ForCandidates(TenantDataContextType context, IReadOnlyCollection<Guid> candidateIds, DateOnly today)
    {
        var ids = candidateIds.Distinct().ToList();
        var result = ids.ToDictionary(x => x, _ => new List<LicenceStateModel>());
        if (ids.Count == 0)
            return result;

        var candidates = await context.Candidate.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, x.Email })
            .ToListAsync();

        var emails = candidates.Select(x => Normalize(x.Email)).Where(x => x != null).Select(x => x!).Distinct().ToList();
        if (emails.Count == 0)
            return result;

        var rows = await context.CandidateCredential.AsNoTracking()
            .Where(x => emails.Contains(x.Party!.CandidateEmail!)
                && x.Status == CandidateCredentialStatusConstants.Verified
                && x.CredentialType!.Category == CredentialCategoryConstants.License)
            .Select(x => new Row { Email = x.Party!.CandidateEmail!, TypeName = x.CredentialType!.Name, IssuingState = x.IssuingState, ExpiresOn = x.ExpiresOn })
            .ToListAsync();

        var byEmail = rows.ToLookup(x => x.Email.Trim().ToLowerInvariant());
        foreach (var candidate in candidates)
        {
            var email = Normalize(candidate.Email);
            if (email == null)
                continue;

            result[candidate.Id] = LicenceStateRules.Resolve(byEmail[email].Select(x => new LicenceFact(x.TypeName, x.IssuingState, x.ExpiresOn)), today);
        }

        return result;
    }

    /// <summary>The ids of the candidates holding a Valid licence for at least one of <paramref name="states"/> (upper-case codes) on <paramref name="today"/>. Expired licences never match.
    /// Unknown codes match nobody. An empty list of states matches nobody.</summary>
    public static async Task<List<Guid>> CandidateIdsLicensedIn(TenantDataContextType context, IReadOnlyCollection<string> states, DateOnly today)
    {
        var wanted = states.Select(x => x.Trim().ToUpperInvariant()).Where(x => x.Length > 0).ToHashSet(StringComparer.Ordinal);
        if (wanted.Count == 0)
            return [];

        // Expired licences can never match, so they are not even read.
        var rows = await context.CandidateCredential.AsNoTracking()
            .Where(x => x.Status == CandidateCredentialStatusConstants.Verified
                && x.CredentialType!.Category == CredentialCategoryConstants.License
                && x.Party!.CandidateEmail != null
                && (x.ExpiresOn == null || x.ExpiresOn >= today))
            .Select(x => new Row { Email = x.Party!.CandidateEmail!, TypeName = x.CredentialType!.Name, IssuingState = x.IssuingState, ExpiresOn = x.ExpiresOn })
            .ToListAsync();

        var matchingEmails = rows
            .GroupBy(x => x.Email.Trim().ToLowerInvariant())
            .Where(g => LicenceStateRules.ValidStates(g.Select(x => new LicenceFact(x.TypeName, x.IssuingState, x.ExpiresOn)), today).Overlaps(wanted))
            .Select(g => g.Key)
            .ToList();
        if (matchingEmails.Count == 0)
            return [];

        return await context.Candidate.AsNoTracking()
            .Where(x => x.Email != null && matchingEmails.Contains(x.Email.ToLower()))
            .Select(x => x.Id)
            .ToListAsync();
    }

    /// <summary>The wallet owner key: the trimmed lower-case email (what <c>Party.CandidateEmail</c> stores), or null for none.</summary>
    private static string? Normalize(string? email) => string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();

    private sealed class Row
    {
        public string Email { get; init; } = string.Empty;
        public string TypeName { get; init; } = string.Empty;
        public string? IssuingState { get; init; }
        public DateOnly? ExpiresOn { get; init; }
    }
}
