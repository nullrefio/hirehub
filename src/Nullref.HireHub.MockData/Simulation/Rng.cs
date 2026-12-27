namespace Nullref.HireHub.MockData.Simulation;

/// <summary>
/// mulberry32 - the same tiny, seedable generator northwindtherapy's MockDataSeeder threads through
/// everything. One instance per seeding run, created once and passed down, so the SHAPE of the data
/// (who gets hired, which stage a ticket stalls in, which source a candidate came from) is identical
/// on every run. Nothing in this project calls Random.Shared or derives randomness from a Guid.
/// Changing the draw order or count anywhere reshuffles everything after it - fine, nothing asserts
/// literal values - but don't expect row-for-row identical output after such a change.
/// </summary>
public sealed class Rng(uint seed)
{
    private uint _state = seed;

    public uint NextUInt()
    {
        unchecked
        {
            _state += 0x6D2B79F5;
            var t = _state;
            t = (t ^ (t >> 15)) * (t | 1);
            t ^= t + (t ^ (t >> 7)) * (t | 61);
            return t ^ (t >> 14);
        }
    }

    /// <summary>[0, 1)</summary>
    public double NextDouble() => NextUInt() / 4294967296.0;

    /// <summary>[minInclusive, maxExclusive)</summary>
    public int Next(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive) return minInclusive;
        return minInclusive + (int)(NextDouble() * (maxExclusive - minInclusive));
    }

    public bool Chance(double probability) => NextDouble() < probability;

    public T Pick<T>(IReadOnlyList<T> items) => items[Next(0, items.Count)];

    /// <summary>Picks by weight. Weights need not sum to 1.</summary>
    public T PickWeighted<T>(IReadOnlyList<(T Item, double Weight)> items)
    {
        var total = items.Sum(x => x.Weight);
        var roll = NextDouble() * total;
        foreach (var (item, weight) in items)
        {
            if (roll < weight) return item;
            roll -= weight;
        }
        return items[^1].Item;
    }

    /// <summary>Fisher-Yates over a copy.</summary>
    public List<T> Shuffle<T>(IEnumerable<T> source)
    {
        var list = source.ToList();
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = Next(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }

    public List<T> Sample<T>(IReadOnlyList<T> items, int count) => Shuffle(items).Take(Math.Min(count, items.Count)).ToList();
}
