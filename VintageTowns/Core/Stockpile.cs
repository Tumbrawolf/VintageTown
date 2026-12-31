using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>
/// How much of a bulk material a town has any use for keeping (decision 575). Past it nothing more is collected, and what is over
/// is cleared out when the chests run short. Each kind counts together: all rocks as stone, every wood as logs. With a storehouse
/// that has room, everything is kept.
/// </summary>
public static class Stockpile
{
    // By how the code path starts
    private static readonly (string kind, int most)[] Limits =
    {
        ("stone-", 64), ("rock-", 128), ("flint", 48), ("stick", 64), ("log-", 128), ("packeddirt", 128),
        ("cattailtops", 64), ("papyrustops", 64), ("drygrass", 64), ("flaxfibers", 64), ("honeycomb", 64), ("beeswax", 24), ("clearquartz", 16), ("candle", 8), ("treeseed-", 32), ("ore-", 128), ("nugget-", 128), ("charcoal", 64), ("hide-", 32), ("leather-", 32), ("linen-", 32), ("flaxtwine", 64),
    };

    /// <summary>The kind a good counts as, or null when there is no limit on it.</summary>
    public static string? Kind(string path) =>
        // Ore and nuggets are counted metal by metal, so plenty of one does not crowd out another (decision 611)
        (path.StartsWith("ore-") || path.StartsWith("nugget-")) && Metals.Of(path) is { } metal ? path.Substring(0, path.IndexOf('-') + 1) + metal
        : Limits.FirstOrDefault(l => path.StartsWith(l.kind)).kind;

    /// <summary>How many of this good's kind are held beyond the limit; below zero is room for more. Goods without a limit are never over.</summary>
    public static int Over(IReadOnlyDictionary<string, int> held, string path)
    {
        if (Kind(path) is not { } kind) return int.MinValue;
        return held.Where(h => Kind(h.Key) == kind).Sum(h => h.Value) - Limits.First(l => kind.StartsWith(l.kind)).most;
    }

    /// <summary>Whether the town holds all it wants of this.</summary>
    public static bool Full(IReadOnlyDictionary<string, int> held, string path) => Over(held, path) >= 0;
}
