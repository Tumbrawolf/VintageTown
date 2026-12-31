using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>
/// What a town trades at its market stall (decision 624): it sells what it holds above what it keeps, and buys what it has less of,
/// for rusty gears, scarce goods costing more. Pure rules.
/// </summary>
public static class Market
{
    /// <summary>Gears a new town has to buy with.</summary>
    public const int StartingPurse = 10;

    /// <summary>A kind of goods, by how its code path starts: so many to a lot, gears for a lot, and how many the town keeps.</summary>
    public record Good(string Kind, string Name, int Lot, int Gears, int Keep, bool Food = false);

    public static readonly Good[] Goods =
    {
        new("log-", "logs", 4, 1, 48), new("plank-", "planks", 8, 1, 32), new("firewood", "firewood", 8, 1, 32), new("stick", "sticks", 16, 1, 32),
        new("stone-", "stones", 16, 1, 32), new("flint", "flint", 8, 1, 16), new("clay-", "clay", 8, 1, 32), new("drygrass", "dry grass", 16, 1, 32),
        new("cattailtops", "cattail tops", 16, 1, 32), new("papyrustops", "papyrus tops", 16, 1, 32), new("flaxfibers", "flax fibre", 8, 1, 32),
        new("charcoal", "charcoal", 8, 1, 24), new("nugget-", "nuggets", 8, 2, 40), new("ingot-", "ingots", 1, 3, 8),
        new("grain-", "grain", 8, 1, 64, true), new("flour-", "flour", 8, 1, 32, true), new("vegetable-", "vegetables", 8, 1, 48, true),
        new("fruit-", "fruit", 8, 1, 48, true), new("bread-", "bread", 4, 1, 32, true), new("redmeat-", "red meat", 4, 1, 32, true),
        new("poultry-", "poultry", 4, 1, 16, true), new("egg-", "eggs", 4, 1, 8, true), new("seeds-", "seeds", 8, 1, 24),
        new("hide-", "hides", 1, 1, 8), new("leather-", "leather", 1, 2, 8), new("honeycomb", "honeycomb", 2, 1, 4), new("beeswax", "beeswax", 2, 1, 8),
        new("candle", "candles", 2, 1, 8), new("torch-", "torches", 8, 1, 16), new("jug-", "jugs", 1, 1, 4), new("storagevessel-", "storage vessels", 1, 3, 4),
        new("linensack", "linen sacks", 1, 4, 2), new("axe-", "axes", 1, 3, 3), new("pickaxe-", "pickaxes", 1, 3, 3), new("shovel-", "shovels", 1, 2, 3),
        new("hoe-", "hoes", 1, 2, 3), new("knife-", "knives", 1, 2, 3), new("saw-", "saws", 1, 3, 2), new("hammer-", "hammers", 1, 3, 2),
        new("spear-", "spears", 1, 2, 3),
    };

    public static Good? Of(string path) => Goods.FirstOrDefault(g => path.StartsWith(g.Kind));

    private static int Held(IReadOnlyDictionary<string, int> held, Good good) => held.Where(h => Of(h.Key) == good).Sum(h => h.Value);

    /// <summary>
    /// The gears a lot of this costs a buyer, or null when the town will not part with any: it has no more than it keeps, or it is
    /// food and the town is short of food. With little to spare it costs double.
    /// </summary>
    public static int? Price(IReadOnlyDictionary<string, int> held, string path, bool foodShort)
    {
        if (Of(path) is not { } good || good.Food && foodShort) return null;
        int spare = Held(held, good) - good.Keep;
        if (spare < good.Lot || held.GetValueOrDefault(path) < good.Lot) return null;
        return spare < good.Keep / 2 ? good.Gears * 2 : good.Gears;
    }

    /// <summary>The gears the town pays for a lot of this, or null when it wants none. With none at all it pays double.</summary>
    public static int? Pays(IReadOnlyDictionary<string, int> held, string path)
    {
        if (Of(path) is not { } good) return null;
        int have = Held(held, good);
        if (good.Keep - have < good.Lot) return null;
        return have == 0 ? good.Gears * 2 : good.Gears;
    }

    /// <summary>What the town is short of, and what it pays.</summary>
    public static IEnumerable<(Good good, int gears)> Wants(IReadOnlyDictionary<string, int> held)
    {
        foreach (var good in Goods)
        {
            int have = Held(held, good);
            if (good.Keep - have >= good.Lot) yield return (good, have == 0 ? good.Gears * 2 : good.Gears);
        }
    }
}
