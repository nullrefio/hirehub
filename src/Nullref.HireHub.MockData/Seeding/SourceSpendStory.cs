using Nullref.HireHub.Services.Core.Features.Analytics.Services;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Models;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Services;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Utilities;

namespace Nullref.HireHub.MockData.Seeding;

/// <summary>
/// Chunk 69: what the agency spends on each application source, for the healthcare demo tenant (Cedar Grove Health), entered through <see cref="SourceSpendService"/> by the administrator, who holds ManageSourceSpend and ViewRates.
/// Six months ending with the current month (the first of each month), fixed numbers, no random numbers, no new candidates or tickets, so it never shifts an earlier story. Cases on show on the Source yield "Cost per source" card:
/// <list type="bullet">
/// <item>Northwind Therapy: the cheap board (most placements), $410 a start (22,960 over the six months against 56 starts).</item>
/// <item>Harborside Nursing: the volume board with few starts, so it costs about four times more per start ($1,650).</item>
/// <item>Locum Tenens: spend for 4 of the 6 months ("spend entered for 4 of 6 months").</item>
/// <item>Summit Physicians: a handful of applications and no start: spend and no starts (a cost per start cannot be worked out).</item>
/// <item>Referral (text source): referral bonuses every month.</item>
/// <item>Indeed Sponsored (text source): spend for the last 2 months and no applications, so it is listed first as spend with no starts.</item>
/// </list>
/// After saving, the report is read back through <see cref="AnalyticsService.GetSourceRoi"/> and the story fails the seeder if Northwind Therapy does not cost less per start than Harborside Nursing.
/// </summary>
public static class SourceSpendStory
{
    private const int MonthCount = 6;

    // Oldest month first; null = no spend entered that month.
    private static readonly (string Slug, decimal?[] Months, string? Note)[] Clients =
    [
        ("northwindtherapy", [3760m, 3800m, 3820m, 3860m, 3860m, 3860m], null),
        ("harborsidenursing", [4600m, 4600m, 4700m, 4700m, 4700m, 4750m], null),
        ("locumbridge", [null, null, 2800m, 2850m, 2900m, 2890m], null),
        ("summitphysicians", [600m, 600m, 600m, 600m, 600m, 600m], null),
    ];

    private static readonly (string Source, decimal?[] Months)[] TextSources =
    [
        ("Referral", [150m, 150m, 150m, 150m, 150m, 150m]),
        ("Indeed Sponsored", [null, null, null, null, 900m, 900m]),
    ];

    public static async Task Run(SeedContext ctx, DateTime start)
    {
        if (!ctx.Profile.IsHealthcare)
            return;

        await TenantSetup.Step(ctx, ctx.Clamp(start), async () =>
        {
            var service = new SourceSpendService(ctx.ServiceConfig, ctx.JobAuth);
            var analytics = new AnalyticsService(ctx.ServiceConfig, ctx.JobAuth);
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var thisMonth = SourceSpendRules.FirstOfMonth(today);
            var months = Enumerable.Range(0, MonthCount).Select(i => thisMonth.AddMonths(i - (MonthCount - 1))).ToList();

            ctx.As(ctx.AdminKey);

            var clientIds = (await ctx.TenantContext.IntegrationClient.AsNoTracking().Select(x => new { x.Id, x.Slug }).ToListAsync())
                .ToDictionary(x => x.Slug, x => x.Id, StringComparer.Ordinal);

            var saved = 0;
            foreach (var (slug, amounts, note) in Clients)
            {
                if (!clientIds.TryGetValue(slug, out var clientId))
                    continue;

                for (var i = 0; i < MonthCount; i++)
                {
                    if (amounts[i] is not { } amount)
                        continue;

                    await service.Save(new SaveSourceSpendModel { IntegrationClientId = clientId, Month = months[i], Amount = amount, Currency = "USD", Note = note });
                    saved++;
                }
            }

            foreach (var (source, amounts) in TextSources)
            {
                for (var i = 0; i < MonthCount; i++)
                {
                    if (amounts[i] is not { } amount)
                        continue;

                    var note = source == "Referral" ? "Referral bonuses paid" : i == MonthCount - 1 ? "Featured listing" : "Spring promo";
                    await service.Save(new SaveSourceSpendModel { Source = source, Month = months[i], Amount = amount, Currency = "USD", Note = note });
                    saved++;
                }
            }

            // Read the report back the way the Source yield card does and make sure the demo still tells its story.
            var report = await analytics.GetSourceRoi(months[0], thisMonth);
            var therapy = report.Rows.FirstOrDefault(x => x.IntegrationClientId == clientIds.GetValueOrDefault("northwindtherapy"));
            var nursing = report.Rows.FirstOrDefault(x => x.IntegrationClientId == clientIds.GetValueOrDefault("harborsidenursing"));
            ctx.Logger.LogInformation("Source spend: {Saved} cells saved; total {Total} over {Months} months; Northwind Therapy {TherapyStarts} starts at {TherapyCost}, Harborside Nursing {NursingStarts} starts at {NursingCost}",
                saved, report.TotalSpend, report.MonthCount, therapy?.StartCount, therapy?.CostPerStart, nursing?.StartCount, nursing?.CostPerStart);
            foreach (var row in report.Rows)
                ctx.Logger.LogInformation("  ROI row {Name}: {Apps} applications{Suppressed}, submittals {Submittals}, starts {Starts}, spend {Spend} ({SpendMonths} months), per start {PerStart}, GP per $1 {GpPerDollar}",
                    row.Name, row.ApplicationCount, row.IsSuppressed ? " (withheld)" : string.Empty, row.SubmittalCount, row.StartCount, row.Spend, row.MonthsWithSpend, row.CostPerStart, row.GpPerDollar);

            if (therapy?.CostPerStart is not { } therapyCost || nursing?.CostPerStart is not { } nursingCost || therapyCost >= nursingCost)
                throw new InvalidOperationException($"Source spend story broke: Northwind Therapy cost per start ({therapy?.CostPerStart}) must be lower than Harborside Nursing ({nursing?.CostPerStart}). Adjust TicketSources.PlacedPattern or the spend.");
        });
    }
}
