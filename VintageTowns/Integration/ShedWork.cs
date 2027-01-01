using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// What is inside the storage shed once it is built (decision 429): a storage area each for firewood, sticks, stones and planks
/// along two walls, and room between them for the town's chests.
/// </summary>
public static class ShedWork
{
    private static BuildSiteData? Shed(ICoreServerAPI api, TownData town)
    {
        var b = town.Built.Append(town.Site).FirstOrDefault(s => s?.Building == Design.Shed.Key);
        if (b == null || b.Level == 0) return null;
        if (b == town.Site && api.ModLoader.GetModSystem<VintageTownsModSystem>().SiteWork?.HasWork(town) != false) return null;   // still going up
        return b;
    }

    /// <summary>Where chests stand, those against the side walls first.</summary>
    public static IEnumerable<BlockCoord> ChestSpots(ICoreServerAPI api, TownData town)
    {
        if (Shed(api, town) is not { } b) yield break;
        foreach (var (x, z) in ShedPlan.ChestSpots((Facing)b.Faces))
            yield return new BlockCoord(b.Area.X + x, b.Level + 1, b.Area.Z + z);
    }

    /// <summary>Where tool racks hang, and which wall each is on.</summary>
    public static IEnumerable<(BlockCoord at, string wall)> RackSpots(ICoreServerAPI api, TownData town)
    {
        if (Shed(api, town) is not { } b) yield break;
        foreach (var (x, z, wall) in ShedPlan.RackSpots((Facing)b.Faces))
            yield return (new BlockCoord(b.Area.X + x, b.Level + 1, b.Area.Z + z), wall);
    }

    /// <summary>A storage area the town marks itself, unless it is there already or a player took it away.</summary>
    public static bool MarkStore(TownData town, BlockCoord first, BlockCoord last, string goods)
    {
        if (town.Refused.Contains(first) || town.Markers.Any(m => m.Job == WorkAreas.Storage && m.Pos.Equals(first))) return false;
        int id = town.Markers.Count == 0 ? 1 : town.Markers.Max(m => m.Area) + 1;
        town.Markers.Add(new WorkMarker { Job = WorkAreas.Storage, Pos = first, Area = id, Planned = true, Goods = goods });
        town.Markers.Add(new WorkMarker { Job = WorkAreas.Storage, Pos = last, Area = id, Planned = true, Goods = goods });
        return true;
    }

    public static void Furnish(ICoreServerAPI api, TownData town)
    {
        if (Shed(api, town) is not { } b) return;
        if (api.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos(b.Area.X + 3, b.Level, b.Area.Z + 3)) == null) return;
        int y = b.Level + 1;
        foreach (var (goods, x, z) in new[] { ("firewood", 1, 1), ("sticks", 4, 1), ("stones", 1, 5), ("planks", 4, 5) })
        {
            var first = new BlockCoord(b.Area.X + x, y, b.Area.Z + z);
            if (MarkStore(town, first, new BlockCoord(first.X + 1, y, first.Z), goods))
                TownRegistry.Record(town, api.World.Calendar.TotalDays, $"The storage shed has a place for {goods}.");
        }
    }
}
