using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// A water source sunk into the floor of each building where water is used (decision 617): the kitchen and the craft workshop.
/// Somebody carries water to it as they would to a field, once the roof is on, and the cook and tailor then use it.
/// </summary>
public static class WaterBasins
{
    /// <summary>The floor block that becomes this building's basin: at an end of the room, clear of the door, chest and barrels.</summary>
    public static BlockCoord? Cell(TownData town, BuildSiteData b)
    {
        if (b.Level == 0) return null;
        bool alongX = b.Area.Width > b.Area.Depth;
        int long0 = alongX ? b.Area.X : b.Area.Z, longSize = alongX ? b.Area.Width : b.Area.Depth;
        int short0 = alongX ? b.Area.Z : b.Area.X, shortSize = alongX ? b.Area.Depth : b.Area.Width;
        int along;
        if (b.Building == Design.CraftHouse.Key) along = long0 + longSize - 3;
        else if (b.Building == Design.Food.Key && town.Cellar is { } k)
        {
            // The end of the floor farthest from the cellar, which must have solid ground under it
            int cellar0 = alongX ? k.X : k.Z, before = cellar0 - (long0 + 1), after = long0 + longSize - 1 - (cellar0 + Cellar.Size);
            if (before <= 0 && after <= 0) return null;   // an old food building no bigger than its cellar
            along = after >= before ? long0 + longSize - 2 : long0 + 1;
        }
        else return null;
        int across = short0 + shortSize - 2;
        return alongX ? new BlockCoord(along, b.Level, across) : new BlockCoord(across, b.Level, along);
    }

    private static IEnumerable<BuildSiteData> Buildings(TownData town) => town.Built.Append(town.Site).Where(b => b != null)!;

    public static bool IsBasin(TownData town, int x, int y, int z) => Buildings(town).Any(b => Cell(town, b) is { } c && c.X == x && c.Y == y && c.Z == z);

    private static bool Full(IBlockAccessor ba, BlockCoord c) => ba.GetBlock(new BlockPos(c.X, c.Y, c.Z), BlockLayersAccess.Fluid) is { Id: not 0, LiquidCode: "water" };

    /// <summary>Basins still dry, in buildings with their roofs on.</summary>
    public static IEnumerable<BlockCoord> Dry(IBlockAccessor ba, TownData town)
    {
        foreach (var b in Buildings(town))
        {
            if (Cell(town, b) is not { } c || ba.GetChunkAtBlockPos(new BlockPos(c.X, c.Y, c.Z)) == null) continue;
            if (ba.GetRainMapHeightAt(c.X, c.Z) > c.Y + 1 && !Full(ba, c)) yield return c;
        }
    }

    /// <summary>Where to go for water for work in this kind of building: its own basin, or else the nearest natural water.</summary>
    public static BlockCoord? WaterFor(IWorldAccessor world, TownData town, string building)
    {
        foreach (var b in Buildings(town).Where(b => b.Building == building))
            if (Cell(town, b) is { } c && Full(world.BlockAccessor, c)) return c;
        return WaterWork.Source(world, town) is { } s ? new BlockCoord(s.X, s.Y, s.Z) : null;
    }
}
