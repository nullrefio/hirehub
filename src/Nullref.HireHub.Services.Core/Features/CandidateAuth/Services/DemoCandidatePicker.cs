using TenantDataContextType = Nullref.HireHub.DataStorage.TenantDataContext.TenantDataContext;

namespace Nullref.HireHub.Services.Core.Features.CandidateAuth.Services;

/// <summary>One sample candidate the demo sign-in offers: who they are, a one-line summary of their applications and the bits the picking needs.</summary>
public sealed record DemoCandidateOption(Guid CandidateId, string Name, string Email, string Summary, string Stage, int Count);

/// <summary>
/// DEMO SITE ONLY. The one place that picks which sample candidates the demo sign-ins offer, shared by the website's demo links
/// (<see cref="CandidateAuthService.GetDemoLinks"/>) and the mobile app's demo accounts (CandidateMobileAuthService). Only candidates with an email and at
/// least one application qualify; the choice is deterministic.
/// </summary>
public static class DemoCandidatePicker
{
    /// <summary>Up to <paramref name="max"/> sample candidates of the tenant behind <paramref name="context"/>: first the candidate with the most applications (if any
    /// has several), then one per distinct latest stage, then filled up in email order.</summary>
    public static async Task<List<DemoCandidateOption>> Pick(TenantDataContextType context, int max)
    {
        // Bounded, deterministic pool: candidates with an email, in email order.
        var pool = await context.Candidate.AsNoTracking()
            .Where(x => x.Email != null && x.Email != string.Empty)
            .OrderBy(x => x.Email).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.FirstName, x.LastName, x.Email })
            .Take(500)
            .ToListAsync();
        var poolIds = pool.Select(x => x.Id).ToList();

        var tickets = await context.Ticket.AsNoTracking()
            .Where(x => poolIds.Contains(x.CandidateId))
            .Select(x => new
            {
                x.CandidateId,
                x.Id,
                x.CurrentStageEnteredAt,
                JobTitle = x.Job != null ? x.Job.Title : x.Title,
                StageName = x.CurrentStage != null ? (x.CurrentStage.CandidateFacingName ?? x.CurrentStage.Name) : string.Empty,
            })
            .ToListAsync();
        var ticketsByCandidate = tickets.GroupBy(x => x.CandidateId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(t => t.CurrentStageEnteredAt).ThenBy(t => t.Id).ToList());

        var options = new List<DemoCandidateOption>();
        var seenEmails = new HashSet<string>();
        foreach (var candidate in pool)
        {
            var email = candidate.Email!.Trim().ToLowerInvariant();
            if (email.Length == 0 || !ticketsByCandidate.TryGetValue(candidate.Id, out var list) || !seenEmails.Add(email))
                continue;

            var latest = list[0];
            var latestText = string.IsNullOrEmpty(latest.StageName) ? latest.JobTitle : $"{latest.JobTitle} — {latest.StageName}";
            var summary = list.Count == 1 ? $"Applied to {latestText}" : $"{list.Count} applications, latest: {latestText}";
            options.Add(new DemoCandidateOption(candidate.Id, $"{candidate.FirstName} {candidate.LastName}".Trim(), email, summary, latest.StageName, list.Count));
        }

        // Variety, still deterministic.
        var picked = new List<DemoCandidateOption>();
        var multi = options.Where(x => x.Count > 1).OrderByDescending(x => x.Count).FirstOrDefault();
        if (multi != null && max > 0)
            picked.Add(multi);
        foreach (var option in options)
        {
            if (picked.Count >= max) break;
            if (picked.All(x => x.Email != option.Email) && picked.All(x => x.Stage != option.Stage))
                picked.Add(option);
        }
        foreach (var option in options)
        {
            if (picked.Count >= max) break;
            if (picked.All(x => x.Email != option.Email))
                picked.Add(option);
        }

        return picked;
    }
}
