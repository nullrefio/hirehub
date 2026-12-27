using Nullref.Common.ModelBases.Exceptions;
using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.SourceSpend.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>One ticket of the cohort for the cost report: its source key and name, the Yield bucket it ended in, whether it has started on a non-cancelled assignment, and the gross profit of that assignment to date (null without ViewRates or without rates).</summary>
public readonly record struct RoiTicket(string Key, string Name, Guid? ClientId, SourceYieldStageConstants Stage, bool Started, decimal? GrossProfit);

/// <summary>One month of spend on one source.</summary>
public readonly record struct RoiSpend(string Key, string Name, Guid? ClientId, DateOnly Month, decimal Amount, string Currency);

/// <summary>
/// The pure rules of the cost-per-source report (Chunk 69, DATA-INSIGHTS-CHUNK69-SPEC.md Decisions 5 to 8), so each is tested without a database.
///
/// <b>Months.</b> The range is whole calendar months: <c>from</c> snaps back to the 1st of its month, <c>to</c> forward to the last day of its month; the default is the 6 months ending with the current month; at most 12 months.
/// <b>Counts.</b> Applications, Submittals (Yield bucket Submitted, Interviewed, Offered or Placed) and Starts (a non-cancelled assignment that started on or before today) of the Yield cohort, per source key.
/// <b>Money.</b> Spend is the sum of the monthly rows; a cost per X is spend divided by X, null when there is no spend figure or X is 0, never a fake zero. A source with no spend row has no spend; two currencies are not summed.
/// <b>Small-N.</b> 1 to 4 applications: counts, costs and gross profit withheld, spend kept. Spend with 0 applications identifies nobody and is listed.
/// <b>Order.</b> Sources with spend and no starts first (money going nowhere), then spend descending, applications descending, name.
/// </summary>
public static class SourceRoiRules
{
    public const int MaxMonths = 12;
    public const int DefaultMonths = 6;

    /// <summary>The whole months of a request: the first day of the first month and the last day of the last. A missing <paramref name="to"/> is today, a missing <paramref name="from"/> is <see cref="DefaultMonths"/> months ending with the month of the end. 422 for from after to or more than <see cref="MaxMonths"/> months.</summary>
    public static (DateOnly From, DateOnly To) SnapToMonths(DateOnly? from, DateOnly? to, DateOnly today)
    {
        if (from != null && to != null && from > to)
            throw new RequestValidationException(nameof(from), "The start date must not be after the end date.");

        var end = to ?? today;
        var start = from ?? SourceSpendRules.FirstOfMonth(end).AddMonths(-(DefaultMonths - 1));
        var first = SourceSpendRules.FirstOfMonth(start);
        var last = SourceSpendRules.LastOfMonth(end);
        if (first > last)
            throw new RequestValidationException(nameof(from), "The start date must not be after the end date.");

        if (MonthsBetween(first, last) > MaxMonths)
            throw new RequestValidationException(nameof(to), $"The date range can be at most {MaxMonths} months.");

        return (first, last);
    }

    public static int MonthsBetween(DateOnly first, DateOnly last) => (last.Year - first.Year) * 12 + last.Month - first.Month + 1;

    public static bool CountsAsSubmittal(SourceYieldStageConstants stage)
        => stage is SourceYieldStageConstants.Submitted or SourceYieldStageConstants.Interviewed or SourceYieldStageConstants.Offered or SourceYieldStageConstants.Placed;

    /// <summary>Spend divided by a count, to the cent (away from zero); null when there is no spend figure, or the count is null or 0.</summary>
    public static decimal? Per(decimal? spend, int? count)
        => spend is { } s && count is > 0 ? Math.Round(s / count.Value, 2, MidpointRounding.AwayFromZero) : null;

    /// <summary>The currency of all the spend rows when it is one, else null.</summary>
    public static string? CurrencyOf(IEnumerable<RoiSpend> spend) => SourceSpendRules.Sum(spend.Select(x => (x.Amount, x.Currency))).Currency;

    /// <summary>Total of all the spend rows when they share one currency, else null.</summary>
    public static decimal? TotalSpend(IEnumerable<RoiSpend> spend) => SourceSpendRules.Sum(spend.Select(x => (x.Amount, x.Currency))).Total;

    /// <summary>The report rows (Decisions 5 to 8). With <paramref name="canViewMoney"/> false the spend is ignored altogether and every money field is null.</summary>
    public static List<SourceRoiRowModel> Build(IEnumerable<RoiTicket> tickets, IEnumerable<RoiSpend> spend, bool canViewMoney)
    {
        var ticketGroups = tickets.GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.ToList());
        var spendGroups = canViewMoney ? spend.GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.ToList()) : [];

        var rows = new List<SourceRoiRowModel>();
        foreach (var key in ticketGroups.Keys.Concat(spendGroups.Keys).Distinct())
        {
            ticketGroups.TryGetValue(key, out var group);
            spendGroups.TryGetValue(key, out var spendRows);
            group ??= [];
            spendRows ??= [];

            var applications = group.Count;
            var suppressed = applications is > 0 and < AnalyticsSuppressionHelper.MinimumSampleSize;
            var clientId = group.Count > 0 ? group[0].ClientId : spendRows[0].ClientId;

            var row = new SourceRoiRowModel
            {
                SourceKey = key,
                // Case-insensitive groups can hold "Referral" and "referral": the same text is picked every run. A source with tickets is named as the Yield report names it.
                Name = group.Count > 0
                    ? group.Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal).First()
                    : spendRows.Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal).First(),
                IsIntegrationClient = clientId != null,
                IntegrationClientId = clientId,
                ApplicationCount = applications,
                IsSuppressed = suppressed,
            };

            var (total, _, mixed) = SourceSpendRules.Sum(spendRows.Select(x => (x.Amount, x.Currency)));
            row.Spend = total;
            row.HasMixedCurrency = mixed;
            row.MonthsWithSpend = spendRows.Select(x => x.Month).Distinct().Count();

            if (!suppressed)
            {
                row.SubmittalCount = group.Count(x => CountsAsSubmittal(x.Stage));
                var started = group.Where(x => x.Started).ToList();
                row.StartCount = started.Count;
                row.CostPerApplication = Per(row.Spend, applications);
                row.CostPerSubmittal = Per(row.Spend, row.SubmittalCount);
                row.CostPerStart = Per(row.Spend, row.StartCount);

                if (canViewMoney)
                {
                    // No start is a real zero; starts none of which has rates is "unknown", not zero.
                    row.GrossProfit = started.Count == 0 ? 0m : started.Any(x => x.GrossProfit != null) ? started.Sum(x => x.GrossProfit ?? 0m) : null;
                    row.GpPerDollar = row.GrossProfit is { } gp && row.Spend is { } s && s > 0 ? Math.Round(gp / s, 2, MidpointRounding.AwayFromZero) : null;
                }
            }

            rows.Add(row);
        }

        return rows
            .OrderByDescending(x => x.Spend != null && !x.IsSuppressed && x.StartCount == 0)
            .ThenByDescending(x => x.Spend ?? decimal.MinValue)
            .ThenByDescending(x => x.ApplicationCount)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Started tickets, in the sources that are shown (not suppressed), whose assignment gave no gross profit figure (no rates).</summary>
    public static int StartsWithoutRates(IEnumerable<RoiTicket> tickets, IEnumerable<SourceRoiRowModel> rows)
    {
        var shown = rows.Where(x => !x.IsSuppressed).Select(x => x.SourceKey).ToHashSet();
        return tickets.Count(x => x.Started && x.GrossProfit == null && shown.Contains(x.Key));
    }
}
