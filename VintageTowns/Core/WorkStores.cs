using System;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>What each work building keeps in its own chest (decision 615). Anything not listed goes to the common stores.</summary>
public static class WorkStores
{
    private static readonly (string building, string[] prefixes)[] Kept =
    {
        ("farmhouse", new[] { "seeds-", "hoe-", "scythe-", "wateringcan-", "skep" }),
        ("minershut", new[] { "pickaxe-", "ladder-", "prospectingpick-" }),
        ("guardhouse", new[] { "spear-", "blade-", "bow-", "arrow-", "armor-", "shield-", "bandage-" }),
        ("crafthouse", new[] { "flaxfibers", "flaxtwine", "linen-", "cloth-", "leather", "hide-" }),
        ("smithy", new[] { "ingot-", "nugget-", "metalbit-", "hammer-", "tongs", "crucible-", "toolmold-", "ingotmold-", "charcoal", "metalplate-", "metalnailsandstrips-" }),
        ("lumberyard", new[] { "axe-", "saw-", "log-", "treeseed-" }),
    };

    /// <summary>
    /// Whether a tool goes on a rack in this building (decision 635): a work building hangs its own, the shed whatever is in its
    /// chests, and the longhouse what belongs to no building, or to one the town has not put up yet.
    /// </summary>
    public static bool Hangs(string building, string path, Func<string, bool> built)
    {
        if (building == "shed") return true;
        var owner = BuildingFor(path);
        return building == "longhouse" ? owner == "" || !built(owner) : owner == building;
    }

    /// <summary>The building whose chest this belongs in, or "".</summary>
    public static string BuildingFor(string path) =>
        Kept.FirstOrDefault(k => k.prefixes.Any(p => path.StartsWith(p, StringComparison.Ordinal))).building ?? "";
}
