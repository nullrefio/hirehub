using System.Text.RegularExpressions;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;

namespace Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;

/// <summary>One Verified licence-category credential of a person, reduced to what the licence map needs.</summary>
/// <param name="TypeName">The credential type's name, e.g. "State licence (RN, LPN, ...)" or "Compact (NLC) licence".</param>
/// <param name="IssuingState">The free text the candidate or staff typed: "TX", "Texas", "Compact (NLC)" or null.</param>
/// <param name="ExpiresOn">The expiry date, or null for a licence that does not expire.</param>
public sealed record LicenceFact(string TypeName, string? IssuingState, DateOnly? ExpiresOn);

/// <summary>
/// Chunk 53c: the pure rules of the licence map, so they are testable without a database. The question is "in which US states may this person work?", answered only from licences staff have
/// <b>Verified</b> (a Submitted or Rejected upload proves nothing). The caller passes the Verified credentials of the licence category (<c>CredentialType.Category == License</c>); these rules decide the rest.
///
/// <list type="bullet">
/// <item><b>Which types count.</b> A licence-category type whose name mentions DEA, CDS or a controlled substance is a prescribing registration, not a licence to practise, and is left out. Everything
/// else in the category counts, because tenants name their own types.</item>
/// <item><b>Single-state.</b> The issuing state (a code like "TX" or a name like "Texas"; <c>USStates.Normalize</c>) is the one state. No recognisable state means no map entry, never a guess.</item>
/// <item><b>Compact privilege (Chunk 66b).</b> A credential that <see cref="LicensureCompactCatalog.RecognisePrivilege"/> ties to the PT, OT, ASLP-IC or Counseling compact is a <b>privilege</b>: it counts for its own issuing state only
/// (<see cref="LicenceKindConstants.CompactPrivilege"/>), is never expanded and, if the state is not on that compact's list as written, still counts but carries a <see cref="LicenceStateModel.Warning"/>. No recognisable state means no
/// entry. This is checked before the NLC text, so "PT Compact privilege" never falls through to the NLC; a bare "PT", "OT" or "SLP" (the generic state-licence type) is never a compact.</item>
/// <item><b>Compact.</b> A type or an issuing text that says "compact" or "NLC" is a multistate licence: it covers every member of <see cref="NursingLicensureCompact"/>. If the issuing text names a
/// state that is not a member (a compact type with "CA"), the licence cannot be a multistate one, so it counts for that one state only.</item>
/// <item><b>Valid or expired.</b> No expiry date, or an expiry on or after today, is Valid; before today is Expired. Expired states stay on the map, outlined, and are never counted by the filter.</item>
/// <item><b>One entry per state.</b> The best wins: valid before expired, then a single-state licence before a compact one before a compact privilege (so the solid fill hides the hatching), then the later expiry.</item>
/// </list>
/// </summary>
public static class LicenceStateRules
{
    private static readonly Regex NotALicence = new(@"\b(DEA|CDS|controlled\s+substances?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

    private static readonly Regex CompactText = new(@"\b(compact|NLC)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

    /// <summary>False for a prescribing registration (DEA, CDS); true for everything else in the licence category.</summary>
    public static bool IsLicenceType(string typeName) => !Matches(NotALicence, typeName);

    /// <summary>True when the type name or the issuing text says the licence is a compact (NLC) one.</summary>
    public static bool IsCompact(string typeName, string? issuingState) => Matches(CompactText, typeName) || Matches(CompactText, issuingState);

    /// <summary>Valid when it has no expiry date or expires today or later.</summary>
    public static bool IsValid(DateOnly? expiresOn, DateOnly today) => expiresOn == null || expiresOn.Value >= today;

    /// <summary>The licence map for one person on <paramref name="today"/>: one entry per state, in state-code order.</summary>
    public static List<LicenceStateModel> Resolve(IEnumerable<LicenceFact> facts, DateOnly today)
    {
        var offers = new Dictionary<string, List<Offer>>(StringComparer.Ordinal);
        foreach (var fact in facts)
        {
            if (!IsLicenceType(fact.TypeName))
                continue;

            var status = IsValid(fact.ExpiresOn, today) ? LicenceStatusConstants.Valid : LicenceStatusConstants.Expired;
            var home = USStates.Normalize(fact.IssuingState);

            var privilege = LicensureCompactCatalog.RecognisePrivilege(fact.TypeName, fact.IssuingState);
            if (privilege != null)
            {
                // A privilege is for one remote state and is never expanded; without a state it is nothing (no guess), and it must not fall through to the NLC branch.
                if (home != null)
                {
                    var warning = privilege.PrivilegeStates.Contains(home)
                        ? null
                        : $"{home} is not on the {privilege.Name} list written {privilege.WrittenOn:yyyy-MM-dd}; check the privilege";
                    Add(offers, home, LicenceKindConstants.CompactPrivilege, status, fact, privilege.Key, warning);
                }

                continue;
            }

            if (IsCompact(fact.TypeName, fact.IssuingState) && (home == null || NursingLicensureCompact.IsMember(home)))
            {
                foreach (var state in NursingLicensureCompact.Members)
                    Add(offers, state, LicenceKindConstants.Compact, status, fact, NursingLicensureCompact.Info.Key, null);
            }
            else if (home != null)
            {
                Add(offers, home, LicenceKindConstants.Single, status, fact, null, null);
            }
        }

        var result = new List<LicenceStateModel>(offers.Count);
        foreach (var (state, list) in offers.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            // Valid offers beat expired ones. Among the rest: a single-state licence before a compact one before a privilege (Single = 0, Compact = 1, CompactPrivilege = 2), then the one that lasts longest.
            var valid = list.Where(x => x.Status == LicenceStatusConstants.Valid).ToList();
            var pool = valid.Count > 0 ? valid : list;
            var winner = pool.OrderBy(x => x.Kind).ThenByDescending(x => x.ExpiresOn ?? DateOnly.MaxValue).ThenBy(x => x.TypeName, StringComparer.Ordinal).First();

            result.Add(new LicenceStateModel
            {
                State = state,
                Kind = winner.Kind,
                Status = winner.Status,
                // Covered until the latest expiry among the licences of the winning status; one that never expires means no end date.
                ExpiresOn = pool.Any(x => x.ExpiresOn == null) ? null : pool.Max(x => x.ExpiresOn),
                CredentialType = winner.TypeName,
                CompactKey = winner.CompactKey,
                Warning = winner.Warning,
            });
        }

        return result;
    }

    /// <summary>The state codes that count today: the Valid ones. This is what the "licensed in" filter matches.</summary>
    public static HashSet<string> ValidStates(IEnumerable<LicenceFact> facts, DateOnly today)
        => Resolve(facts, today).Where(x => x.Status == LicenceStatusConstants.Valid).Select(x => x.State).ToHashSet(StringComparer.Ordinal);

    private static void Add(Dictionary<string, List<Offer>> offers, string state, LicenceKindConstants kind, LicenceStatusConstants status, LicenceFact fact, string? compactKey, string? warning)
    {
        if (!offers.TryGetValue(state, out var list))
            offers[state] = list = [];

        list.Add(new Offer(kind, status, fact.TypeName, fact.ExpiresOn, compactKey, warning));
    }

    private static bool Matches(Regex regex, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        try
        {
            return regex.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    private sealed record Offer(LicenceKindConstants Kind, LicenceStatusConstants Status, string TypeName, DateOnly? ExpiresOn, string? CompactKey, string? Warning);
}
