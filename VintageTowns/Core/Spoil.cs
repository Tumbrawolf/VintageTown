using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// What comes out of the ground and where it is put (decision 593): none of it is thrown away. A town that digs has a yard with
/// ground stacks for loose stone and ore, and a floor for crates. Whole blocks wait in the chests until there are crates.
/// </summary>
public static class Spoil
{
    public const int Width = 9, Most = 4;
    /// <summary>The whole yard: two rows of crates with a way between, then stone, then ore.</summary>
    public const int YardDeep = 11, StonesFrom = 4, StonesDeep = 4, OreFrom = 9, OreDeep = 2;

    private static readonly string[] Blocks =
    {
        "soil-", "sand-", "gravel-", "rock-", "cobblestone-", "peat-", "rawclay-", "muddygravel", "sludgygravel", "forestfloor", "bonysoil",
        "crackedrock-", "regolith-",
    };
    private static readonly string[] Loose = { "stone-", "ore-", "nugget-", "crystalizedore-", "clay-", "flint", "gem-" };

    /// <summary>Whether this is a whole block out of the ground, the sort a crate is made for.</summary>
    public static bool Block(string path) => Blocks.Any(b => path.StartsWith(b));

    /// <summary>Whether this came out of the ground, and so is kept however much of it there is.</summary>
    public static bool Dug(string path) => Block(path) || Loose.Any(l => path.StartsWith(l));

    /// <summary>Where crates stand.</summary>
    public static IEnumerable<BlockCoord> CratePlaces(SpoilYard yard)
    {
        foreach (int z in new[] { 0, 2 })
            for (int x = 0; x < Width; x++) yield return new BlockCoord(yard.MinX + x, yard.Y + 1, yard.MinZ + z);
    }
}
