using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Crafting;

namespace VintageTowns.Core.Sleep;

/// <summary>
/// A sleeping town's goods, by the game's own codes, with a running account so nothing can appear or vanish unnoticed
/// (decision 662). What it makes and uses is what gets put into and taken out of the chests when the town wakes.
/// </summary>
public sealed class Ledger
{
    private readonly Dictionary<string, int> start;

    public Dictionary<string, int> Stock { get; }
    public Dictionary<string, int> Made { get; } = new();
    public Dictionary<string, int> Used { get; } = new();

    public Ledger(IReadOnlyDictionary<string, int> counted)
    {
        start = counted.ToDictionary(e => e.Key, e => e.Value);
        Stock = counted.ToDictionary(e => e.Key, e => e.Value);
    }

    public int Count(Ingredient what) => Stock.Where(e => what.Matches(e.Key)).Sum(e => e.Value);

    public bool Has(string pattern) => Stock.Any(e => e.Value > 0 && Recipes.Match(pattern, e.Key));

    public void Add(string code, int count)
    {
        if (count <= 0) return;
        Stock[code] = Stock.GetValueOrDefault(code) + count;
        Made[code] = Made.GetValueOrDefault(code) + count;
    }

    /// <summary>Uses up one ingredient, out of whatever matches it, the largest store first. Nothing is taken if there is not enough.</summary>
    public bool Take(Ingredient what)
    {
        if (Count(what) < what.Quantity) return false;
        int left = what.Quantity;
        foreach (var code in Stock.Where(e => e.Value > 0 && what.Matches(e.Key)).OrderByDescending(e => e.Value).ThenBy(e => e.Key, System.StringComparer.Ordinal)
            .Select(e => e.Key).ToList())
        {
            int n = System.Math.Min(left, Stock[code]);
            Stock[code] -= n;
            Used[code] = Used.GetValueOrDefault(code) + n;
            if ((left -= n) == 0) break;
        }
        return true;
    }

    /// <summary>How much each kind has gone up or down since the town fell asleep.</summary>
    public Dictionary<string, int> Changes() => Stock.Keys.Union(start.Keys)
        .Select(k => (code: k, change: Stock.GetValueOrDefault(k) - start.GetValueOrDefault(k))).Where(c => c.change != 0).ToDictionary(c => c.code, c => c.change);

    /// <summary>Stock before, with what was made and without what was used, is the stock now.</summary>
    public bool Balances() => Stock.Keys.Union(start.Keys).Union(Made.Keys).Union(Used.Keys)
        .All(k => start.GetValueOrDefault(k) + Made.GetValueOrDefault(k) - Used.GetValueOrDefault(k) == Stock.GetValueOrDefault(k) && Stock.GetValueOrDefault(k) >= 0);
}
