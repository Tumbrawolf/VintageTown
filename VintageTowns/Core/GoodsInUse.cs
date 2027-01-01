using System.Linq;
using VintageTowns.Core.Crafting;

namespace VintageTowns.Core;

/// <summary>
/// What a town can do something with (decision 535). Food and tools are recognised from the game by the caller; this is the rest:
/// what recipes use or make, and what gets built, sown or stored in. Anything else a townsperson picks up is dropped, until there
/// is a storehouse with room to keep it for trade.
/// </summary>
public static class GoodsInUse
{
    // Goods no recipe lists, or lists only as its product
    private static readonly string[] Used =
    {
        "seeds-*", "treeseed-*", "sapling-*", "grain-*", "compost", "powder-*", "soil-*", "packeddirt*", "drypackeddirt*", "rammed-*",
        "stonepath-*", "stone-*", "rock-*", "flint", "clay-*", "log-*", "logsection-*", "firewood", "plank-*", "stick", "drygrass", "hay-*", "thatch",
        "slantedroofing*", "ladder-*", "door-*", "bed-*", "roughhewnfence*", "torch-*", "stationarybasket*", "storagevessel*", "chest-*",
        "labeledchest*", "trunk*", "jug-*", "woodbucket*", "wateringcan-*", "baskettrap-*", "arrow-*", "bow-*", "metalnailsandstrips-*",
        "cattailtops", "papyrustops", "claypot-*", "flour-*", "dough-*", "nugget-*", "ore-*", "ingot-*",
        "crucible-*", "toolmold-*", "charcoal", "pickaxehead-*", "hammerhead-*", "axehead-*", "shovelhead-*", "hoehead-*", "hide-*", "leather-*", "lime", "powder-borax", "ore-borax", "seashell-*", "stone-limestone", "stone-chalk", "stone-*marble", "barrel", "flaxtwine", "linen-*",
        "bowl-*", "crock-*", "oillamp-*", "ingotmold-*", "metallamellae-*", "bladehead-*", "blade-*", "anvil-*", "prospectingpick*", "fat*",
        "saw-*", "sawblade-*", "spear*", "arrowhead-*", "knife*", "scythe*", "shears-*", "chisel-*", "wrench-*", "cleaver*", "tongsmetal-*",
        "crowbar-*", "metalchain-*", "metalplate-*", "metalscale-*", "armor-*", "anvil-*",
        "toolrack-*", "basket-normal-*", "linensack", "backpack-*", "hunterbackpack", "miningbag",
        "egg-*",
        "skep-*", "honeycomb", "beeswax", "candle", "clearquartz", "lantern-*",   // kept to use or sell; nothing is made from it yet (decision 613)
        "flaxfibers",   // nothing is made from it yet; the flax rows build up a stock for when it is (decision 554)
    };

    /// <summary>Whether the town has a use for a game good, by its code path. Roots only count while there is water to plant them in.</summary>
    public static bool HasUse(string path, bool rootsWanted)
    {
        if (path is "cattailroot" or "papyrusroot") return rootsWanted;
        if (Spoil.Dug(path)) return true;
        if (Used.Any(p => Recipes.Match(p, path))) return true;
        string code = "game:" + path;
        return Recipes.All.Concat(Recipes.All.SelectMany(Bootstrap.InStone)).Any(r => r.Code == code || r.Inputs.Any(i => i.Matches(code)));
    }

    /// <summary>
    /// Plant litter that may be thrown out of a full chest: only what townspeople themselves bring in, never a player's goods.
    /// A mushroom only goes when it is no use, which leaves the ones that can be eaten.
    /// </summary>
    public static bool IsLitter(string path) => path.StartsWith("flower-") || path.StartsWith("mushroom-") || path is "cattailroot" or "papyrusroot" or "rot";
}
