using Nullref.HireHub.Services.Core.Features.Submittal.Utilities;
using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.Assignment.Utilities;

/// <summary>One active Do Not Return that applies to a person (Chunk 67b): the evaluation that holds it, how far it reaches, the facility it was set at (and that facility's client) and when it was set.</summary>
public sealed record DoNotReturnHit(Guid EvaluationId, DoNotReturnScopeConstants Scope, Guid FacilityId, string FacilityName, Guid? ClientId, string? ClientName, DateTime SetAt);

/// <summary>
/// "Is this clinician barred from this facility or client?" (Chunk 67b, DATA-INSIGHTS-CHUNK67-SPEC.md decision 6). Static over the tenant context, like <c>SubmittalDuplicates</c>, so no service constructor changes. One definition for every enforcement
/// point (submit, stage move, redeploy, the board pill, the candidate-side exclusion), so the warning and the refusal can never disagree.
/// <para>An <b>active</b> Do Not Return is an evaluation with <c>DoNotReturn</c> set and not cleared. It applies to the candidate it was recorded for <b>and</b> to every candidate row with the same normalized e-mail (the same person rule as
/// <see cref="SubmittalDuplicates"/>). A <see cref="DoNotReturnScopeConstants.Facility"/> Do Not Return blocks jobs at the assignment's facility; a <see cref="DoNotReturnScopeConstants.Client"/> one blocks jobs at any facility of that facility's
/// client. A job with no facility record is never blocked (never guessed). No visibility filter: enforcement must hold whatever the caller may see, and the text names the facility, never a job.</para>
/// </summary>
public static class DoNotReturnLookup
{
    /// <summary>The active Do Not Returns of the ticket's person (candidate id plus same-e-mail rows) that match the ticket's job facility or that facility's client, newest first. Empty when the job has no facility, the ticket is unknown or nothing matches.</summary>
    public static async Task<List<DoNotReturnHit>> ForTicket(TenantDataContextType context, Guid ticketId)
    {
        var ticket = await context.Ticket.AsNoTracking()
            .Where(x => x.Id == ticketId)
            .Select(x => new
            {
                x.CandidateId,
                FacilityId = x.Job!.FacilityId,
                ClientId = x.Job.ClientFacility != null ? x.Job.ClientFacility.ClientId : (Guid?)null,
            })
            .FirstOrDefaultAsync();
        if (ticket?.FacilityId is not { } facilityId)
            return [];

        var all = await ForCandidates(context, [ticket.CandidateId]);
        return all.TryGetValue(ticket.CandidateId, out var hits)
            ? hits.Where(x => Matches(x, facilityId, ticket.ClientId)).ToList()
            : [];
    }

    /// <summary>The active Do Not Returns of each given candidate (their own and those of every candidate row with the same normalized e-mail), newest first, in one pass over the evaluations for the board and the redeploy queue. A candidate with none is <b>absent</b> from the
    /// result (use <c>TryGetValue</c>). The hits are not narrowed to a job: pass each to <see cref="Matches"/> with the job's facility and client.</summary>
    public static async Task<Dictionary<Guid, List<DoNotReturnHit>>> ForCandidates(TenantDataContextType context, IReadOnlyCollection<Guid> candidateIds)
    {
        var result = new Dictionary<Guid, List<DoNotReturnHit>>();
        if (candidateIds.Count == 0)
            return result;

        var wanted = candidateIds.Distinct().ToList();
        var people = await context.Candidate.AsNoTracking()
            .Where(x => wanted.Contains(x.Id))
            .Select(x => new { x.Id, x.Email })
            .ToListAsync();
        var emailOf = people.ToDictionary(x => x.Id, x => SubmittalDuplicateRules.NormalizeEmail(x.Email));
        var emails = emailOf.Values.OfType<string>().Distinct().ToList();

        // Every candidate row that is the same person as one of the wanted ones: itself, or another row with the same normalized e-mail.
        var sameEmail = emails.Count == 0
            ? []
            : await context.Candidate.AsNoTracking()
                .Where(x => x.Email != null && emails.Contains(x.Email.Trim().ToLower()))
                .Select(x => new { x.Id, x.Email })
                .ToListAsync();
        var idsByEmail = sameEmail
            .GroupBy(x => SubmittalDuplicateRules.NormalizeEmail(x.Email)!)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList());

        var personIds = wanted.Concat(sameEmail.Select(x => x.Id)).Distinct().ToList();
        var rows = await context.AssignmentEvaluation.AsNoTracking()
            .Where(x => x.DoNotReturn && x.DoNotReturnClearedAt == null
                && x.DoNotReturnScope != null
                && x.Assignment!.FacilityId != null
                && personIds.Contains(x.Assignment.CandidateId))
            .Select(x => new
            {
                x.Id,
                Scope = x.DoNotReturnScope!.Value,
                CandidateId = x.Assignment!.CandidateId,
                FacilityId = x.Assignment.FacilityId!.Value,
                FacilityName = x.Assignment.ClientFacility!.Name,
                ClientId = (Guid?)x.Assignment.ClientFacility.ClientId,
                ClientName = x.Assignment.ClientFacility.Client != null ? x.Assignment.ClientFacility.Client.Name : null,
                SetAt = x.DoNotReturnSetAt ?? x.RecordedAt,
            })
            .ToListAsync();
        if (rows.Count == 0)
            return result;

        foreach (var id in wanted)
        {
            var own = new HashSet<Guid> { id };
            if (emailOf.GetValueOrDefault(id) is { } email && idsByEmail.TryGetValue(email, out var sameIds))
                own.UnionWith(sameIds);

            var hits = rows
                .Where(x => own.Contains(x.CandidateId))
                .OrderByDescending(x => x.SetAt).ThenBy(x => x.Id)
                .Select(x => new DoNotReturnHit(x.Id, x.Scope, x.FacilityId, x.FacilityName, x.ClientId, x.ClientName, x.SetAt))
                .ToList();
            if (hits.Count > 0)
                result[id] = hits;
        }

        return result;
    }

    /// <summary>True when the hit blocks a job at <paramref name="jobFacilityId"/> / <paramref name="jobClientId"/> (the client of that facility). A facility-scoped hit needs the same facility; a client-scoped hit needs the same client. A job with no facility (both null) is never blocked.</summary>
    public static bool Matches(DoNotReturnHit hit, Guid? jobFacilityId, Guid? jobClientId) => hit.Scope switch
    {
        DoNotReturnScopeConstants.Facility => jobFacilityId.HasValue && hit.FacilityId == jobFacilityId.Value,
        DoNotReturnScopeConstants.Client => jobClientId.HasValue && hit.ClientId.HasValue && hit.ClientId.Value == jobClientId.Value,
        _ => false,
    };

    /// <summary>"Do Not Return at St. Mary's (facility), set 2026-09-12." or "Do Not Return at any Mercy Health facility (client), set 2026-09-12." For staff screens and 422 bodies only; never shown to a candidate.</summary>
    public static string Message(DoNotReturnHit hit)
    {
        var date = hit.SetAt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return hit.Scope == DoNotReturnScopeConstants.Client
            ? $"Do Not Return at any {(string.IsNullOrWhiteSpace(hit.ClientName) ? "facility of the client" : $"{hit.ClientName} facility")} (client), set {date}."
            : $"Do Not Return at {hit.FacilityName} (facility), set {date}.";
    }
}
