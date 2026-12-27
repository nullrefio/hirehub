using Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

namespace Nullref.HireHub.Services.Core.Features.SourceSpend.Utilities;

/// <summary>
/// The pure rules of source spend (Chunk 69, DATA-INSIGHTS-CHUNK69-SPEC.md), so each is tested without a database.
///
/// <b>The matching rule lives here and in <see cref="SourceYieldRules"/> only.</b> A ticket's key is <c>SourceYieldRules.SourceKey(ticket.IntegrationClientId, SourceYieldRules.SourceName(clientName, ticket.Source))</c>; a spend row's key is
/// <see cref="KeyFor"/>, which calls the same two functions, so the Source yield report and the spend grid cannot drift. An integration client is matched by id (a renamed client stays one row, and its "Label / sub-source" tickets merge);
/// anything else by its trimmed, lower-cased text. "Indeed" and "indeed " are one source, "Indeed.com" is another (a known gap: the grid offers a picker of known sources).
/// </summary>
public static class SourceSpendRules
{
    /// <summary>The most months the grid shows at once.</summary>
    public const int MaxMonths = 24;

    /// <summary>The most a month's spend on one source may be.</summary>
    public const decimal MaxAmount = 10_000_000m;

    /// <summary>The earliest and latest month accepted (a typo guard).</summary>
    public static readonly DateOnly EarliestMonth = new(2000, 1, 1);
    public static readonly DateOnly LatestMonth = new(2100, 1, 1);

    public static DateOnly FirstOfMonth(DateOnly day) => new(day.Year, day.Month, 1);

    public static DateOnly LastOfMonth(DateOnly day) => new(day.Year, day.Month, DateTime.DaysInMonth(day.Year, day.Month));

    /// <summary>Every month from the month of <paramref name="from"/> to the month of <paramref name="to"/>, as the first day of each; empty when <paramref name="from"/> is in a later month.</summary>
    public static List<DateOnly> Months(DateOnly from, DateOnly to)
    {
        var months = new List<DateOnly>();
        for (var month = FirstOfMonth(from); month <= to; month = month.AddMonths(1))
            months.Add(month);
        return months;
    }

    /// <summary>True for the label tickets without any source carry; spend cannot be entered for it.</summary>
    public static bool IsManual(string? source) => string.Equals(source?.Trim(), SourceYieldRules.ManualSourceName, StringComparison.OrdinalIgnoreCase);

    /// <summary>The key a spend row is matched on: the client's id for an integration client (the label never matters), else the trimmed source text ignoring case.</summary>
    public static string KeyFor(Guid? integrationClientId, string? source)
        => integrationClientId is { } id
            ? SourceYieldRules.SourceKey(id, string.Empty)
            : SourceYieldRules.SourceKey(null, SourceYieldRules.SourceName(null, source));

    /// <summary>The total of some amounts, when they share one currency: <c>(null, null, false)</c> for none, <c>(total, currency, false)</c> for one currency, <c>(null, null, true)</c> when two currencies are mixed (never summed).</summary>
    public static (decimal? Total, string? Currency, bool Mixed) Sum(IEnumerable<(decimal Amount, string Currency)> amounts)
    {
        var list = amounts.ToList();
        if (list.Count == 0)
            return (null, null, false);

        var currencies = list.Select(x => x.Currency.Trim().ToUpperInvariant()).Distinct().ToList();
        return currencies.Count == 1 ? (list.Sum(x => x.Amount), currencies[0], false) : (null, null, true);
    }

    /// <summary>An amount as stored: null stays null (it means "no spend"), anything else with two decimals, away from zero.</summary>
    public static decimal Normalise(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    /// <summary>True when the amount is in range and has no more than two decimals.</summary>
    public static bool IsValidAmount(decimal amount) => amount >= 0 && amount <= MaxAmount && Normalise(amount) == amount;
}
