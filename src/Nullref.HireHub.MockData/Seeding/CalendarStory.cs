using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.Calendar.Services;
using Nullref.HireHub.Services.Core.Features.CandidateCredential.Services;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 61: the Calendar on day one. The page shows the current month, and the other stories already put something of every kind into it for the healthcare demo tenant (Cedar Grove Health): booked interviews and self-scheduling
/// offers (planned a few days ahead, plus the ones that already happened this month), placements that start and end this month (AssignmentStory, SpreadStory), expiring credentials (CredentialStory) and submittals (the history). This
/// story adds no data. It reads the month back through <see cref="CalendarService"/> the way the page does (which also runs every calendar query on PostgreSQL), logs the count of each kind and the Unscheduled list, and warns when a kind
/// came out empty, so a month that happens to have nothing (a seed near the end of a month has little ahead of it) is visible in the seed log.
/// </summary>
public static class CalendarStory
{
    public static async Task Run(SeedContext ctx, DateTime start)
    {
        if (!ctx.Profile.IsHealthcare)
            return;

        await TenantSetup.Step(ctx, ctx.Clamp(start), async () =>
        {
            ctx.As(ctx.AdminKey);
            var calendar = new CalendarService(ctx.ServiceConfig, ctx.JobAuth, new CredentialExpiryRadarService(ctx.ServiceConfig, ctx.JobAuth));
            var today = AssignmentRules.TodayUtc();
            var first = new DateOnly(today.Year, today.Month, 1);
            var last = first.AddMonths(1).AddDays(-1);

            var month = await calendar.GetEvents(first, last);
            var unscheduled = await calendar.GetUnscheduled();

            // A recruiter's own view, as the page's "Mine" chip shows it.
            var recruiter = ctx.Users.ContainsKey("luis") ? "luis" : ctx.AdminKey;
            ctx.As(recruiter);
            var mine = await calendar.GetEvents(first, last, mine: true);
            var mineUnscheduled = await calendar.GetUnscheduled(mine: true);

            var counts = CalendarEventKindCounts(month.Events.Select(x => x.Kind));
            ctx.Logger.LogInformation("Calendar ({From} to {To}, admin): {Counts}; unscheduled: {Unscheduled}; as {Recruiter}, mine: {Mine} events, {MineUnscheduled} unscheduled",
                first, last, string.Join(", ", counts), unscheduled.Total, recruiter, mine.Events.Count, mineUnscheduled.Total);

            foreach (var kind in Enum.GetValues<CalendarEventKindConstants>().Where(k => month.Events.All(e => e.Kind != k)))
                ctx.Logger.LogWarning("Calendar: no {Kind} event in {From:yyyy-MM}; the month has nothing of that kind to show", kind, first);
        });
    }

    private static IEnumerable<string> CalendarEventKindCounts(IEnumerable<CalendarEventKindConstants> kinds)
    {
        var byKind = kinds.GroupBy(x => x).ToDictionary(x => x.Key, x => x.Count());
        return Enum.GetValues<CalendarEventKindConstants>().Select(k => $"{k} {byKind.GetValueOrDefault(k)}");
    }
}
