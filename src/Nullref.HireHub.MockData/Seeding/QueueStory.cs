using Nullref.HireHub.Services.Core.Features.BoardSignals.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;
using Nullref.HireHub.Services.Core.Features.Queue.Models;
using Nullref.HireHub.Services.Core.Features.Queue.Services;
using Nullref.HireHub.Services.Core.Features.SavedView.Models;
using Nullref.HireHub.Services.Core.Features.Ticket.Services;
using Nullref.HireHub.Services.Core.Filtering;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 60b: the Queues page on day one. The admin pins two of the shared board views into the rail as custom queues (the interview view and the screening view), then the seed reads every queue back through
/// <see cref="QueueService"/> the way the page does and logs the counts, so a queue that came out empty is visible in the seed log. Every fixed queue is a rule on data the other stories already create
/// (applications nobody has answered, submittals past the window, tickets past their stage target, interview stages with nothing booked, finished interviews without feedback, expiring credentials, placements ending soon);
/// this story adds no data of its own.
/// </summary>
public static class QueueStory
{
    public static async Task Run(SeedContext ctx, DateTime start)
    {
        var t = start;
        DateTime Next()
        {
            var at = ctx.Clamp(t);
            t = t.AddSeconds(3);
            return at;
        }

        var admin = ctx.AdminKey;

        await TenantSetup.Step(ctx, Next(), async () =>
        {
            ctx.As(admin);
            var screenViewName = ctx.Profile.IsHealthcare ? "Credential screening queue" : "Screening queue";
            var views = (await ctx.SavedView.List(SavedViewSubjectConstants.TicketBoard)).Items
                .Where(x => x.OwnerUserId == ctx.Users[admin])
                .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(x => x.Key, x => x.First().Id, StringComparer.OrdinalIgnoreCase);
            foreach (var name in new[] { "Interviewing now", screenViewName })
            {
                if (views.TryGetValue(name, out var id))
                    await ctx.SavedView.SaveQueuePin(id, new SaveSavedViewQueuePinModel { Pinned = true });
            }
        });

        await TenantSetup.Step(ctx, Next(), async () =>
        {
            ctx.As(admin);
            var filter = new TicketFilterEvaluator();
            var grid = new TicketGridService(ctx.ServiceConfig, ctx.JobAuth, filter, new BoardSignalsService(ctx.ServiceConfig, ctx.JobAuth, filter));
            var queues = new QueueService(ctx.ServiceConfig, ctx.JobAuth, filter, grid, new CredentialExpiryRadarService(ctx.ServiceConfig, ctx.JobAuth));

            var counts = await queues.GetCounts();
            var mine = await queues.GetCounts(mine: true);
            var firstPage = new List<string>();
            foreach (var item in counts.Items)
            {
                var page = await queues.List(item.Kind, new QueueListQueryModel { PageSize = 5 });
                firstPage.Add($"{item.Kind} {item.Count} ({page.Items.Count} on page 1)");
            }

            var pinned = new List<string>();
            foreach (var view in counts.Pinned)
            {
                var page = await queues.ListSavedView(view.SavedViewId, new QueueListQueryModel { PageSize = 5 });
                pinned.Add($"'{view.Name}' {view.Count} ({page.Items.Count} on page 1)");
            }

            ctx.Logger.LogInformation("Queues (admin): {Counts}; mine: {Mine}; pinned: {Pinned}",
                string.Join(", ", firstPage), string.Join(", ", mine.Items.Select(x => $"{x.Kind} {x.Count}")), string.Join(", ", pinned));
        });
    }
}
