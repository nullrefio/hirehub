using Nullref.HireHub.Services.Core.Features.Assignment.Utilities;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Models;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Services;
using Nullref.HireHub.Services.Core.Features.RecruiterTarget.Utilities;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 62b: weekly recruiter targets for the healthcare demo tenant (Cedar Grove Health), created through <see cref="RecruiterTargetService"/> by the administrator, who holds every permission including ViewRates.
/// The page and the tiles are populated on day one and every rule is on show:
/// <list type="bullet">
/// <item>Team defaults: 10 submittals, 8 interviews, 6 offers and 6 starts a week (2026-10-20: raised from 5/2/1 so the desk tiles read about 60-120% of target, not 350-700%), plus a team spread target. The submittal default was 8 until eight weeks ago (a replaced row, so the history reads), and a raise to 12 is
/// already scheduled for next Monday (an upcoming row that changes nothing yet).</item>
/// <item>Personal targets that override the default: a stretch submittal target for Mara Ellison, a lower one for Devon Pike, who is newer, a higher interview target for Luis and a larger spread target for Luis.</item>
/// </list>
/// Other tenants have no targets, so their desk and Team tab look exactly as before. No random numbers, so it never shifts the seed.
/// </summary>
public static class RecruiterTargetStory
{
    public static async Task Run(SeedContext ctx, DateTime start)
    {
        if (!ctx.Profile.IsHealthcare)
            return;

        await TenantSetup.Step(ctx, ctx.Clamp(start), async () =>
        {
            var service = new RecruiterTargetService(ctx.ServiceConfig, ctx.JobAuth, ctx.Audit);
            var today = AssignmentRules.TodayUtc();
            var thisMonday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));

            ctx.As(ctx.AdminKey);

            async Task Add(string? userKey, RecruiterTargetMetricConstants metric, decimal perWeek, DateOnly from)
            {
                if (userKey != null && !ctx.Users.ContainsKey(userKey))
                    return;
                await service.Create(new SaveRecruiterTargetModel { UserId = userKey == null ? null : ctx.Users[userKey], Metric = metric, PerWeek = perWeek, EffectiveFrom = from });
            }

            // Team defaults (the first rows are old enough to have been in force for the whole 12-week sparkline).
            await Add(null, RecruiterTargetMetricConstants.Submittals, 8, thisMonday.AddDays(-7 * 16));
            await Add(null, RecruiterTargetMetricConstants.Submittals, 10, thisMonday.AddDays(-7 * 8));
            await Add(null, RecruiterTargetMetricConstants.Submittals, 12, thisMonday.AddDays(7));
            await Add(null, RecruiterTargetMetricConstants.Interviews, 8, thisMonday.AddDays(-7 * 16));
            await Add(null, RecruiterTargetMetricConstants.Offers, 6, thisMonday.AddDays(-7 * 16));
            await Add(null, RecruiterTargetMetricConstants.Starts, 6, thisMonday.AddDays(-7 * 16));
            await Add(null, RecruiterTargetMetricConstants.Spread, 3000, thisMonday.AddDays(-7 * 16));

            // Personal targets override the team default for that metric only.
            await Add("mara", RecruiterTargetMetricConstants.Submittals, 14, thisMonday.AddDays(-7 * 6));
            await Add("devon", RecruiterTargetMetricConstants.Submittals, 6, thisMonday.AddDays(-7 * 6));
            await Add("luis", RecruiterTargetMetricConstants.Interviews, 7, thisMonday.AddDays(-7 * 4));
            await Add("luis", RecruiterTargetMetricConstants.Submittals, 5, thisMonday.AddDays(-7 * 4));
            await Add("luis", RecruiterTargetMetricConstants.Spread, 4500, thisMonday.AddDays(-7 * 4));

            // Read them back the way the page, My Desk and the Team tab do (a real PostgreSQL query each), and log what is in force today.
            var rows = (await service.List()).Items;
            var book = await RecruiterTargetQueries.Load(ctx.TenantContext, today, includeSpread: true, [ctx.Users["luis"]]);
            ctx.Logger.LogInformation("Targets: {Rows} rows, {InForce} in force; Luis today: submittals {Submittals}, interviews {Interviews}, spread {Spread}",
                rows.Count, rows.Count(x => x.Status == RecruiterTargetStatusConstants.InForce),
                book.Resolve(ctx.Users["luis"], RecruiterTargetMetricConstants.Submittals, today)?.PerWeek,
                book.Resolve(ctx.Users["luis"], RecruiterTargetMetricConstants.Interviews, today)?.PerWeek,
                book.Resolve(ctx.Users["luis"], RecruiterTargetMetricConstants.Spread, today)?.PerWeek);
        });
    }
}
