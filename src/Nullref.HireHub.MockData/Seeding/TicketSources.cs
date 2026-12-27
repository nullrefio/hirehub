using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 55c: tells the demo tenant's job-board story, so the "Source yield" report (Which job board sends people we actually place?) shows a meaningful picture on day one. The stories create every staff-added application through
/// <c>TicketService</c>, which leaves <c>Ticket.Source</c> and <c>Ticket.IntegrationClientId</c> empty, so without this step every Cedar Grove application would be "Manual". Runs inside <see cref="Integrations.Run"/>, once the job-board
/// clients exist, and writes the two columns directly (a push through the Integration API is the only real writer of <c>IntegrationClientId</c>, and the seeder does not call the Integration API; job ownership is written the same way).
///
/// The rule, applied to the applications that have no source yet, oldest first (ties by the candidate's e-mail, which is unique and does not change between runs), is deliberately a fixed pattern and not random, so a re-seed gives the same picture:
/// <list type="bullet">
/// <item>Candidates the staff "Refer" action created keep the word <c>Referral</c>.</item>
/// <item>For the rest, by how far the application got (the same reach rule and buckets as the report, <see cref="SourceYieldRules.Classify"/>): the applications that were placed come mostly from Northwind Therapy and Locum Tenens, a few from
/// Harborside Nursing; the middle of the funnel is shared out; and the applications that stopped early come mostly from Harborside Nursing, which therefore sends the volume and few placements. Every pattern also has a slot for "no source", which
/// stays Manual (a recruiter added it), and Summit Physicians gets a handful of early applications, too few to chart (the small-N case).</item>
/// </list>
/// The report's figures are therefore a story, not a measurement of the seed's own random draws. A tenant without integration clients (Brightwater) is left alone. The Candidate.Source values (LinkedIn, Indeed...) are untouched, so the older
/// Source effectiveness report, which groups by the candidate's origin, shows what it always did.
/// </summary>
public static class TicketSources
{
    private const string Therapy = "northwindtherapy";
    private const string Nursing = "harborsidenursing";
    private const string Locum = "locumbridge";
    private const string Coker = "summitphysicians";

    // null = leave it Manual. The patterns are cycled in order, one step per application in the group.
    private static readonly string?[] PlacedPattern = [Therapy, Locum, Therapy, Nursing, Therapy];
    private static readonly string?[] FarPattern = [Therapy, Nursing, Locum, Therapy, null, Nursing];
    private static readonly string?[] EarlyPattern = [Nursing, Nursing, Nursing, null, Coker, Nursing, Therapy, Nursing, Locum];

    public static async Task Run(SeedContext ctx, IReadOnlyDictionary<string, Guid> clientIds, DateTime at)
    {
        var clients = ctx.Profile.IntegrationClients.Where(x => clientIds.ContainsKey(x.Slug)).ToDictionary(x => x.Slug, StringComparer.Ordinal);
        if (clients.Count == 0)
            return;

        await TenantSetup.Step(ctx, at, async () =>
        {
            var stages = (await ctx.TenantContext.PipelineStage.AsNoTracking().Select(x => new { x.Id, x.Ordinal, x.Kind, x.Milestone }).ToListAsync())
                .ToDictionary(x => x.Id, x => new ReachedStage(x.Ordinal, x.Kind, x.Milestone));
            var moves = (await ctx.TenantContext.TicketStageTransition.AsNoTracking().Select(x => new { x.TicketId, x.ToStageId }).Distinct().ToListAsync())
                .GroupBy(x => x.TicketId)
                .ToDictionary(g => g.Key, g => g.Where(x => stages.ContainsKey(x.ToStageId)).Select(x => stages[x.ToStageId]).ToList());

            var tickets = await ctx.TenantContext.Ticket
                .Include(x => x.Candidate)
                .Include(x => x.CurrentStage)
                .Where(x => x.Source == null && x.IntegrationClientId == null)
                .ToListAsync();

            var counters = new Dictionary<SourceYieldStageConstants, int>();
            foreach (var ticket in tickets.OrderBy(x => x.CreatedTimestamp).ThenBy(x => x.Candidate!.Email, StringComparer.Ordinal))
            {
                if (string.Equals(ticket.Candidate!.Source, "Referral", StringComparison.Ordinal))
                {
                    ticket.Source = "Referral";
                    continue;
                }

                var reached = moves.TryGetValue(ticket.Id, out var list) ? [.. list] : new List<ReachedStage>();
                if (stages.TryGetValue(ticket.CurrentStageId, out var current))
                    reached.Add(current);

                var bucket = SourceYieldRules.Classify(reached, ticket.CurrentStage!.Kind);
                var pattern = bucket switch
                {
                    SourceYieldStageConstants.Placed => PlacedPattern,
                    SourceYieldStageConstants.Offered or SourceYieldStageConstants.Interviewed => FarPattern,
                    _ => EarlyPattern,
                };
                // Counters are per pattern, so the placed applications cycle through their own pattern independently of the others.
                var group = pattern == PlacedPattern ? SourceYieldStageConstants.Placed : pattern == FarPattern ? SourceYieldStageConstants.Interviewed : SourceYieldStageConstants.RejectedEarly;
                counters.TryGetValue(group, out var step);
                counters[group] = step + 1;

                var slug = pattern[step % pattern.Length];
                if (slug == null || !clients.TryGetValue(slug, out var client))
                    continue;

                ticket.IntegrationClientId = clientIds[slug];
                ticket.Source = client.SourceLabel;
            }

            await ctx.TenantContext.SaveChangesAsync();
        });
    }
}
