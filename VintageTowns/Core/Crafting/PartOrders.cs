using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Building;

namespace VintageTowns.Core.Crafting;

/// <summary>
/// The parts a crafter makes ahead for the building that is staked out (decision 576): what is still to be put up, less what the
/// town already holds, in batches of each recipe.
/// </summary>
public static class PartOrders
{
    /// <summary>Batches wanted of each recipe; a recipe with nothing left to make is listed with none.</summary>
    public static Dictionary<string, int> For(int doors, int roof, int ridge, int beds, int walls, IReadOnlyDictionary<string, int> held)
    {
        int Held(string start) => held.Where(h => h.Key.StartsWith(start)).Sum(h => h.Value);
        static int Batches(int short_, int per) => short_ <= 0 ? 0 : (short_ + per - 1) / per;
        return new Dictionary<string, int>
        {
            ["door"] = Batches(doors - Held("door-crude"), 1),
            ["roof"] = Batches(roof - Held("slantedroofing-thatch-"), 4),
            ["ridge"] = Batches(ridge - Held("slantedroofingridge-thatch-"), 4),
            ["bed"] = Batches(beds - Held("bed-hay-"), 1),
            // A wall block is rammed earth, or planks where the town has them
            ["rammed"] = Batches(walls - Held("rammed-") - Held("plank-") / WallPlan.PlanksPerBlock, 6),
        };
    }
}
