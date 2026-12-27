using Nullref.HireHub.Services.Core.Features.Analytics.Models;
using Nullref.HireHub.Services.Core.Features.CandidateAvailability.Utilities;
using Nullref.HireHub.Services.Core.Features.JobMatch.Utilities;

namespace Nullref.HireHub.Services.Core.Features.Analytics.Utilities;

/// <summary>
/// The rules of the supply-vs-demand grid (Chunk 66a, DATA-INSIGHTS-CHUNK66-SPEC.md Decisions 66a-4 to 66a-7), pure so they are testable without a database.
///
/// <b>Demand</b> is the Demand report's (<see cref="DemandRules.Build"/>, never re-implemented): open openings by specialty row and state column. <b>Supply</b> is people on the bench (<see cref="BenchSnapshot"/>), each counted once per cell
/// and once per row, column and grand total, however many specialties or licences map there.
/// <b>Column.</b> A bench person counts in their valid licence states (NLC expanded) that are also preferred states, when at least one preferred entry reads as a state; "NLC" and similar entries are ignored. No valid state: the "Unknown state"
/// column. Valid states but none preferred: not in the grid, counted in <c>OutsidePreferenceCount</c> (never guessed).
/// <b>Row.</b> Each specialty of the person goes into every demand row it matches (<see cref="JobMatchRules.SpecialtyMatches"/>); a specialty that matches none goes into a supply-only row of its own (case-merged, first spelling in ordinal order);
/// a person with no specialty goes into "No specialty".
/// <b>Reading.</b> Gap = supply minus demand; ratio = gap over the larger of the two, from -1 to 1; the band cuts the ratio at 0.5 (<see cref="Band"/>). The catch-all row and column are shown but never read as a gap.
/// <b>Small N.</b> A supply figure of 1 to 4 people (cell, row, column, licensed supply) is withheld, its gap, ratio and band with it; zero is never withheld. A bench of 1 to 4 people withholds every supply figure and adds no supply-only rows or
/// columns. Demand is never withheld.
/// </summary>
public static class SupplyDemandRules
{
    /// <summary>Supply minus demand over the larger of the two is read as "strong" from this share.</summary>
    public const decimal StrongFrom = 0.5m;

    public static SupplyDemandReportModel Build(IEnumerable<DemandJob> demand, BenchSnapshot bench, DateOnly asOf, int horizonDays, int minimumSampleSize)
    {
        var grid = DemandRules.Build(demand);
        var suppressed = bench.OnBench.Count > 0 && bench.OnBench.Count < minimumSampleSize;
        var people = suppressed ? [] : bench.OnBench;

        // Supply-only specialty spellings: one per case-insensitive text, the first in ordinal order.
        var demandRowKeys = grid.Rows.Where(x => !x.IsUnspecified).Select(x => x.Key).ToList();
        var unmatched = people
            .SelectMany(p => p.Specialties)
            .Where(s => !demandRowKeys.Any(k => JobMatchRules.SpecialtyMatches(s, k)))
            .GroupBy(s => s, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Min(StringComparer.Ordinal)!, StringComparer.OrdinalIgnoreCase);

        var cellPeople = new Dictionary<(string Row, string Column), HashSet<string>>();
        var rowPeople = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var columnPeople = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var licensedPeople = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var outside = 0;

        foreach (var person in people)
        {
            foreach (var state in person.ValidStates)
                Add(licensedPeople, state, person.Email);

            string[] columns;
            if (person.ValidStates.Count == 0)
            {
                columns = [DemandRules.UnknownStateKey];
            }
            else
            {
                columns = person.PreferredStates.Count == 0 ? [.. person.ValidStates] : [.. person.ValidStates.Where(person.PreferredStates.Contains)];
                if (columns.Length == 0)
                {
                    outside++;
                    continue;
                }
            }

            var rows = new HashSet<string>(StringComparer.Ordinal);
            if (person.Specialties.Count == 0)
            {
                rows.Add(DemandRules.NoSpecialtyKey);
            }
            else
            {
                foreach (var specialty in person.Specialties)
                {
                    var matched = demandRowKeys.Where(k => JobMatchRules.SpecialtyMatches(specialty, k)).ToList();
                    if (matched.Count == 0)
                        rows.Add(unmatched[specialty]);
                    else
                        rows.UnionWith(matched);
                }
            }

            foreach (var row in rows)
            {
                Add(rowPeople, row, person.Email);
                foreach (var column in columns)
                {
                    if (!cellPeople.TryGetValue((row, column), out var set))
                        cellPeople[(row, column)] = set = new HashSet<string>(StringComparer.Ordinal);
                    set.Add(person.Email);
                }
            }

            foreach (var column in columns)
                Add(columnPeople, column, person.Email);
        }

        int? Supply(int count) => suppressed || (count > 0 && count < minimumSampleSize) ? null : count;
        bool Withheld(int count) => suppressed || (count > 0 && count < minimumSampleSize);

        var rowModels = grid.Rows
            .Select(x => (x.Key, x.Name, x.IsUnspecified, SupplyOnly: false, Demand: x.OpenOpenings))
            .Concat(rowPeople.Keys
                .Where(k => grid.Rows.All(r => r.Key != k))
                .Select(k => (Key: k, Name: k == DemandRules.NoSpecialtyKey ? DemandRules.NoSpecialtyName : k, IsUnspecified: k == DemandRules.NoSpecialtyKey, SupplyOnly: true, Demand: 0)))
            .Select(x =>
            {
                var count = rowPeople.TryGetValue(x.Key, out var set) ? set.Count : 0;
                return new SupplyDemandRowModel { Key = x.Key, Name = x.Name, IsUnspecified = x.IsUnspecified, IsSupplyOnly = x.SupplyOnly, Supply = Supply(count), SupplyWithheld = Withheld(count), Demand = x.Demand };
            })
            .OrderBy(x => x.IsUnspecified)
            .ThenBy(x => x.IsSupplyOnly)
            .ThenByDescending(x => x.Demand + (x.Supply ?? 0))
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .ToList();

        var columnKeys = grid.Columns.Select(x => x.Key)
            .Concat(columnPeople.Keys)
            .Concat(licensedPeople.Keys)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var columnModels = columnKeys
            .Select(key =>
            {
                var demandColumn = grid.Columns.FirstOrDefault(x => x.Key == key);
                var unknown = key == DemandRules.UnknownStateKey;
                var count = columnPeople.TryGetValue(key, out var set) ? set.Count : 0;
                var licensed = licensedPeople.TryGetValue(key, out var licensedSet) ? licensedSet.Count : 0;
                return new SupplyDemandColumnModel
                {
                    Key = key,
                    Name = unknown ? DemandRules.UnknownStateName : key,
                    IsUnknown = unknown,
                    Supply = Supply(count),
                    SupplyWithheld = Withheld(count),
                    LicensedSupply = unknown ? null : Supply(licensed),
                    LicensedSupplyWithheld = !unknown && Withheld(licensed),
                    Demand = demandColumn?.OpenOpenings ?? 0,
                };
            })
            .OrderBy(x => x.IsUnknown)
            .ThenByDescending(x => x.Demand + (x.Supply ?? 0))
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .ToList();

        var rowOrder = rowModels.Select((x, i) => (x.Key, i)).ToDictionary(x => x.Key, x => x.i, StringComparer.Ordinal);
        var columnOrder = columnModels.Select((x, i) => (x.Key, i)).ToDictionary(x => x.Key, x => x.i, StringComparer.Ordinal);
        var rowCatchAll = rowModels.ToDictionary(x => x.Key, x => x.IsUnspecified, StringComparer.Ordinal);
        var demandCells = grid.Cells.ToDictionary(x => (x.RowKey, x.ColumnKey));

        var cellKeys = demandCells.Keys.Concat(cellPeople.Keys).Distinct().ToList();
        var cells = cellKeys
            .OrderBy(k => rowOrder[k.Item1])
            .ThenBy(k => columnOrder[k.Item2])
            .Select(k =>
            {
                var count = cellPeople.TryGetValue((k.Item1, k.Item2), out var set) ? set.Count : 0;
                var open = demandCells.TryGetValue(k, out var d) ? d.OpenOpenings : 0;
                var withheld = Withheld(count);
                var cell = new SupplyDemandCellModel
                {
                    RowKey = k.Item1,
                    ColumnKey = k.Item2,
                    Supply = Supply(count),
                    SupplyWithheld = withheld,
                    Demand = open,
                    DemandJobs = d?.JobCount ?? 0,
                    Band = SupplyDemandBandConstants.Withheld,
                };
                if (!withheld)
                {
                    cell.Gap = count - open;
                    cell.GapRatio = Ratio(count, open);
                    cell.Band = Band(count, open, rowCatchAll[k.Item1] || k.Item2 == DemandRules.UnknownStateKey);
                }

                return cell;
            })
            .ToList();

        return new SupplyDemandReportModel
        {
            ReportType = ReportTypeConstants.Snapshot,
            AsOf = asOf,
            HorizonDays = horizonDays,
            MinimumSampleSize = minimumSampleSize,
            IsSuppressed = suppressed,
            BenchCount = suppressed ? null : bench.OnBench.Count,
            OpenOpeningCount = grid.OpenOpeningCount,
            StaleExcludedCount = bench.StaleCount,
            BusyExcludedCount = bench.BusyCount,
            OutsidePreferenceCount = outside,
            AvailabilityStaleAfterDays = AvailabilityRules.StaleAfterDays,
            Rows = rowModels,
            Columns = columnModels,
            Cells = cells,
        };
    }

    /// <summary>How a cell reads. <paramref name="catchAll"/> (the No-specialty row or the Unknown-state column) is never read as a gap. Otherwise: no gap is Balanced; a positive gap is a surplus, strong from half of the larger number; a negative one is unmet, likewise.</summary>
    public static SupplyDemandBandConstants Band(int supply, int demand, bool catchAll)
    {
        if (catchAll)
            return SupplyDemandBandConstants.NotCompared;

        var gap = supply - demand;
        if (gap == 0)
            return SupplyDemandBandConstants.Balanced;

        var ratio = Math.Abs(Ratio(supply, demand));
        if (gap > 0)
            return ratio >= StrongFrom ? SupplyDemandBandConstants.StrongSurplus : SupplyDemandBandConstants.Surplus;

        return ratio >= StrongFrom ? SupplyDemandBandConstants.StrongUnmet : SupplyDemandBandConstants.Unmet;
    }

    /// <summary>The gap over the larger of supply and demand, three decimals, from -1 to 1 (zero when both are zero).</summary>
    public static decimal Ratio(int supply, int demand)
    {
        var larger = Math.Max(supply, demand);
        return larger == 0 ? 0m : Math.Round((decimal)(supply - demand) / larger, 3, MidpointRounding.AwayFromZero);
    }

    private static void Add(Dictionary<string, HashSet<string>> map, string key, string email)
    {
        if (!map.TryGetValue(key, out var set))
            map[key] = set = new HashSet<string>(StringComparer.Ordinal);
        set.Add(email);
    }
}
