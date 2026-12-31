using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>
/// What kind of goods a thing is, so that the storage shed can keep one kind to a chest (decision 417). Pure rules.
/// </summary>
public static class GoodsKind
{
    public const string Seeds = "seeds", Food = "food", Metal = "metal", Building = "building", Fuel = "fuel", Cloth = "cloth", Clay = "clay",
        Tools = "tools", Other = "other";

    /// <summary>The words a player may write on a chest to give it a kind.</summary>
    public static readonly string[] All = { Seeds, Food, Metal, Building, Fuel, Cloth, Clay, Tools };

    private static readonly (string kind, string[] starts)[] ByPath =
    {
        (Seeds, new[] { "seeds-", "treeseed-", "sapling-" }),
        (Fuel, new[] { "firewood", "charcoal", "peatbrick", "coke" }),
        (Metal, new[] { "nugget-", "ore-", "ingot-", "crucible-", "toolmold-", "ingotmold-", "metalplate-", "metalchain-", "metalscale-", "metallamellae-",
            "metalnailsandstrips-", "pickaxehead-", "hammerhead-", "axehead-", "shovelhead-", "hoehead-", "bladehead-", "knifeblade-", "sawblade-",
            "spearhead-", "arrowhead-", "scythehead-", "cleaverhead-", "anvil" }),
        (Clay, new[] { "clay-", "claypot-", "bowl-", "crock-", "jug-", "storagevessel-", "wateringcan-", "mold-", "shingle", "claybrick", "flowerpot" }),
        (Cloth, new[] { "flaxfibers", "flaxtwine", "linen", "hide-", "leather-", "armor-", "clothes-", "basket-normal-", "backpack-", "hunterbackpack", "miningbag" }),
        (Building, new[] { "plank-", "stone-", "rock-", "brick", "thatch", "hay-", "slantedroofing", "ladder-", "door-", "bed-", "roughhewnfence", "soil-",
            "packeddirt", "drypackeddirt", "rammed-", "stonepath-", "sand-", "gravel-", "log-", "logsection-", "stick", "drygrass", "cattailtops", "papyrustops" }),
        (Food, new[] { "grain-", "flour-", "dough-", "bread-", "vegetable-", "fruit-", "redmeat-", "bushmeat-", "poultry-", "mushroom-", "legume-", "fat",
            "honeycomb", "egg-", "cheese-", "pemmican" }),
    };

    /// <summary>The kind of a thing by its code path; <paramref name="tool"/> says whether it is a tool or weapon.</summary>
    public static string Of(string path, bool tool = false)
    {
        if (tool) return Tools;
        foreach (var (kind, starts) in ByPath)
            if (starts.Any(s => path.StartsWith(s, StringComparison.Ordinal))) return kind;
        return Other;
    }

    /// <summary>The kind a chest has taken: the one that fills most of its slots; "" for an empty chest.</summary>
    public static string Holding(IEnumerable<string> kinds) =>
        kinds.GroupBy(k => k).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).FirstOrDefault() ?? "";

    /// <summary>The kind a player's label asks for, or "" when it names none.</summary>
    public static string Labelled(string? label) =>
        string.IsNullOrWhiteSpace(label) ? "" : All.FirstOrDefault(k => label.Contains(k, StringComparison.OrdinalIgnoreCase)) ?? "";

    /// <summary>How well a chest suits goods of a kind, best first: its own kind, then an empty one, then any other.</summary>
    public static int Suits(string chest, string goods) => chest == goods ? 0 : chest == "" ? 1 : 2;
}
