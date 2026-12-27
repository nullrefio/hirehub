using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Models;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Utilities;
using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;
using TenantEntity = Nullref.HireHub.DataStorage.TenantDataContext.Entity;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;

/// <summary>One person (a wallet owner, keyed by the lower-cased email) on the bench. <see cref="CandidateId"/> is the first of their candidate records by last name, first name, id.</summary>
/// <param name="Email">The trimmed lower-case email.</param>
/// <param name="Specialties">Their availability specialties, trimmed, no empty entries.</param>
/// <param name="ValidStates">The states of their Valid licences today (an NLC licence counts for every member state; privileges per Chunk 66b).</param>
/// <param name="PreferredStates">Their preferred states that read as a US state code or name (entries like "NLC" are ignored); empty means no restriction.</param>
/// <param name="FreeFrom">The first day inside the horizon on which they are free to start.</param>
public sealed record BenchPerson(string Email, Guid CandidateId, IReadOnlyList<string> Specialties, IReadOnlySet<string> ValidStates, IReadOnlySet<string> PreferredStates, DateOnly FreeFrom);

/// <summary>The people on the bench, and how many fresh-looking people were left out as stale or busy (people with an availability row and a candidate record only).</summary>
public sealed record BenchSnapshot(List<BenchPerson> OnBench, int StaleCount, int BusyCount);

/// <summary>
/// Chunk 66a: the database reads behind the supply side of the supply-vs-demand grid and the candidate-list bench filters, on top of the pure <see cref="BenchRules"/>. It takes the context rather than being a service
/// (like <see cref="LicenceStateEngine"/>) so the grid and the candidate list use the very same code, and does no permission check: the caller has already established that the viewer may see these people.
///
/// <b>Person</b> is the wallet owner: the normalised email on <c>Party.CandidateEmail</c>. A candidate with no email has no availability and no licences, so is never on the bench; two candidate records with one email are one person.
/// A person with an availability row but no candidate record is skipped (nobody to link to). <b>Reads</b> (a fixed count): availability rows with their owner's email (one), the candidate records of those emails (one), the live
/// assignments of those candidates (one; not read at all when nobody has a fresh window), and the licence map of one candidate per person on the bench (two). The jsonb window list is filtered in memory.
/// </summary>
public static class BenchEngine
{
    public static async Task<BenchSnapshot> Load(TenantDataContextType context, DateOnly today, int horizonDays, DateTime nowUtc)
    {
        var rows = await ReadAvailability(context);
        if (rows.Count == 0)
            return new BenchSnapshot([], 0, 0);

        var emails = rows.Select(x => x.Email).ToList();
        var candidates = await ReadCandidates(context, emails);
        var candidatesByEmail = candidates.ToLookup(x => x.Email);

        var horizonEnd = today.AddDays(horizonDays);
        var staleCount = 0;
        var fresh = new List<AvailabilityRow>();
        foreach (var row in rows)
        {
            if (!candidatesByEmail.Contains(row.Email))
                continue;

            if (AvailabilityRules.IsStale(row.ConfirmedAt, nowUtc))
                staleCount++;
            else
                fresh.Add(row);
        }

        var withWindow = fresh.Where(x => x.Windows.Any(w => w.From <= horizonEnd && w.To >= today)).ToList();
        if (withWindow.Count == 0)
            return new BenchSnapshot([], staleCount, 0);

        var candidateIds = withWindow.SelectMany(x => candidatesByEmail[x.Email]).Select(x => x.Id).ToList();
        var assignments = await context.Assignment.AsNoTracking()
            .Where(x => candidateIds.Contains(x.CandidateId) && (x.Status == null || x.Status != AssignmentStatusConstants.Cancelled) && x.EndDate >= today && x.StartDate <= horizonEnd)
            .Select(x => new { x.CandidateId, x.StartDate, x.EndDate })
            .ToListAsync();
        var emailByCandidate = candidates.ToDictionary(x => x.Id, x => x.Email);
        var busyByEmail = assignments.ToLookup(x => emailByCandidate[x.CandidateId], x => new BusySpan(x.StartDate, x.EndDate));

        var busyCount = 0;
        var free = new List<(AvailabilityRow Row, Guid CandidateId, DateOnly FreeFrom)>();
        foreach (var row in withWindow)
        {
            var result = BenchRules.Evaluate(
                row.Windows.Select(w => new AvailabilityWindowModel { From = w.From, To = w.To }).ToList(),
                row.ConfirmedAt,
                busyByEmail[row.Email].ToList(),
                today,
                horizonDays,
                nowUtc);
            if (result.Outcome == BenchOutcome.Busy)
                busyCount++;
            else if (result.Outcome == BenchOutcome.OnBench)
                free.Add((row, candidatesByEmail[row.Email].First().Id, result.FreeFrom!.Value));
        }

        var licences = await LicenceStateEngine.ForCandidates(context, free.Select(x => x.CandidateId).ToList(), today);
        var onBench = free
            .Select(x => new BenchPerson(
                x.Row.Email,
                x.CandidateId,
                x.Row.Specialties.Select(s => s.Trim()).Where(s => s.Length > 0).ToList(),
                licences[x.CandidateId].Where(l => l.Status == LicenceStatusConstants.Valid).Select(l => l.State).ToHashSet(StringComparer.Ordinal),
                x.Row.PreferredStates.Select(USStates.Normalize).Where(s => s != null).Select(s => s!).ToHashSet(StringComparer.Ordinal),
                x.FreeFrom))
            .OrderBy(x => x.Email, StringComparer.Ordinal)
            .ToList();

        return new BenchSnapshot(onBench, staleCount, busyCount);
    }

    /// <summary>
    /// The candidate ids (every candidate record of each matching person) for the candidate-list bench filters: people on the bench within <paramref name="horizonDays"/> who also match <paramref name="specialty"/> ("~none~" = no specialties,
    /// otherwise any of their specialties matches by <see cref="JobMatchRules.SpecialtyMatches"/>) and <paramref name="benchState"/> ("unknown" = no valid licence state; otherwise the state is one of their valid states and, when they
    /// named preferred states, one of those). Both are optional. An empty result means nobody matches, never "no filter".
    /// </summary>
    public static async Task<List<Guid>> CandidateIds(TenantDataContextType context, int horizonDays, string? specialty, string? benchState, DateOnly today, DateTime nowUtc)
    {
        var snapshot = await Load(context, today, horizonDays, nowUtc);
        var state = string.IsNullOrWhiteSpace(benchState) ? null : benchState.Trim();
        var matching = snapshot.OnBench
            .Where(x => MatchesSpecialty(x.Specialties, specialty))
            .Where(x => state == null || MatchesState(x, state))
            .Select(x => x.Email)
            .ToList();

        return await CandidateIdsOf(context, matching);
    }

    /// <summary>The candidate ids (every record) of the people whose availability row has a matching specialty ("~none~" = a row with no specialties), bench or not: the candidate list's <c>specialty</c> filter on its own.</summary>
    public static async Task<List<Guid>> CandidateIdsWithSpecialty(TenantDataContextType context, string specialty)
    {
        var rows = await ReadAvailability(context);
        var matching = rows.Where(x => MatchesSpecialty(x.Specialties, specialty)).Select(x => x.Email).ToList();
        return await CandidateIdsOf(context, matching);
    }

    private static bool MatchesSpecialty(IReadOnlyList<string> specialties, string? wanted)
    {
        if (string.IsNullOrWhiteSpace(wanted))
            return true;

        var clean = specialties.Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        return wanted.Trim() == DemandRules.NoSpecialtyKey
            ? clean.Count == 0
            : clean.Any(x => JobMatchRules.SpecialtyMatches(x, wanted));
    }

    private static bool MatchesState(BenchPerson person, string state)
    {
        if (state.Equals(DemandRules.UnknownStateKey, StringComparison.OrdinalIgnoreCase))
            return person.ValidStates.Count == 0;

        var code = state.ToUpperInvariant();
        return person.ValidStates.Contains(code) && (person.PreferredStates.Count == 0 || person.PreferredStates.Contains(code));
    }

    private static async Task<List<Guid>> CandidateIdsOf(TenantDataContextType context, List<string> emails)
    {
        if (emails.Count == 0)
            return [];

        return await context.Candidate.AsNoTracking()
            .Where(x => x.Email != null && emails.Contains(x.Email.ToLower()))
            .Select(x => x.Id)
            .ToListAsync();
    }

    private static async Task<List<AvailabilityRow>> ReadAvailability(TenantDataContextType context)
    {
        var rows = await context.CandidateAvailability.AsNoTracking()
            .Where(x => x.Party!.CandidateEmail != null)
            .Select(x => new { Email = x.Party!.CandidateEmail!, x.Windows, x.PreferredStates, x.Specialties, x.ConfirmedAt })
            .ToListAsync();

        return rows
            .Where(x => !string.IsNullOrWhiteSpace(x.Email))
            .Select(x => new AvailabilityRow(x.Email.Trim().ToLowerInvariant(), x.Windows, x.PreferredStates, x.Specialties, x.ConfirmedAt))
            .ToList();
    }

    private static async Task<List<CandidateRow>> ReadCandidates(TenantDataContextType context, List<string> emails)
    {
        var rows = await context.Candidate.AsNoTracking()
            .Where(x => x.Email != null && emails.Contains(x.Email.ToLower()))
            .Select(x => new { x.Id, Email = x.Email!, x.LastName, x.FirstName })
            .ToListAsync();

        return rows
            .OrderBy(x => x.LastName, StringComparer.Ordinal)
            .ThenBy(x => x.FirstName, StringComparer.Ordinal)
            .ThenBy(x => x.Id)
            .Select(x => new CandidateRow(x.Id, x.Email.Trim().ToLowerInvariant()))
            .ToList();
    }

    private sealed record AvailabilityRow(string Email, List<TenantEntity.AvailabilityWindow> Windows, List<string> PreferredStates, List<string> Specialties, DateTime ConfirmedAt);

    private sealed record CandidateRow(Guid Id, string Email);
}
