using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// What comes out of the ground and where it is put (decision 593): none of it is thrown away. Whole blocks are heaped in a spoil
/// yard, in rows two wide with a way between, two high; loose stone and ore lie in ground stacks beside them.
/// </summary>
public static class Heaps
{
    public const int Width = 9, Deep = 9, High = 2, Most = 4;
    /// <summary>The whole yard with its stacks: the heaps, a gap, stone, a gap, ore.</summary>
    public const int YardDeep = 17, StonesFrom = 10, StonesDeep = 4, OreFrom = 15, OreDeep = 2;

    private static readonly string[] Blocks =
    {
        "soil-", "sand-", "gravel-", "rock-", "cobblestone-", "peat-", "rawclay-", "muddygravel", "sludgygravel", "forestfloor", "bonysoil",
        "crackedrock-", "regolith-",
    };
    private static readonly string[] Loose = { "stone-", "ore-", "nugget-", "crystalizedore-", "clay-", "flint", "gem-" };

    /// <summary>Whether this is a block that goes on a heap.</summary>
    public static bool Heapable(string path) => Blocks.Any(b => path.StartsWith(b));

    /// <summary>Whether this came out of the ground, and so is kept however much of it there is.</summary>
    public static bool Dug(string path) => Heapable(path) || Loose.Any(l => path.StartsWith(l));

    /// <summary>Where blocks may be heaped, in the order they are filled: the bottom of every place first.</summary>
    public static IEnumerable<BlockCoord> Cells(SpoilYard yard)
    {
        for (int layer = 1; layer <= High; layer++)
            for (int x = 0; x < Width; x++)
            {
                if (x % 3 == 2) continue;
                for (int z = 0; z < Deep; z++) yield return new BlockCoord(yard.MinX + x, yard.Y + layer, yard.MinZ + z);
            }
    }
}
