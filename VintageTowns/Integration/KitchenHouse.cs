using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// The kitchen in the food building (decision 615): the cooking fire, oven and quern stand along its walls, in the part past the
/// cellar, once it is built. A town with none, or with a food building too small for one, cooks by its chests as before.
/// </summary>
public static class KitchenHouse
{
    private static BuildSiteData? House(TownData town) =>
        town.Built.Append(town.Site).FirstOrDefault(b => b is { Level: not 0 } && b.Building == Core.Building.Design.Food.Key);

    /// <summary>Floor cells by the long walls that are not over the cellar.</summary>
    private static IEnumerable<BlockCoord> Cells(TownData town)
    {
        if (town.Cellar is not { } k || House(town) is not { } b) yield break;
        bool alongX = b.Area.Width > b.Area.Depth;
        int long0 = alongX ? b.Area.X : b.Area.Z, longSize = alongX ? b.Area.Width : b.Area.Depth;
        int short0 = alongX ? b.Area.Z : b.Area.X, shortSize = alongX ? b.Area.Depth : b.Area.Width;
        int cellar0 = alongX ? k.X : k.Z;
        foreach (int across in new[] { short0 + 1, short0 + shortSize - 2 })
            for (int along = long0 + 1; along <= long0 + longSize - 2; along++)
            {
                if (along >= cellar0 && along < cellar0 + Core.Building.Cellar.Size) continue;
                var cell = alongX ? new BlockCoord(along, b.Level + 1, across) : new BlockCoord(across, b.Level + 1, along);
                if (WaterBasins.Cell(town, b) is { } basin && basin.X == cell.X && basin.Z == cell.Z) continue;
                yield return cell;
            }
    }

    public static bool Holds(TownData town, BlockCoord? at) => at is { } c && Cells(town).Contains(c);

    /// <summary>A free place in the kitchen, once the food building stands.</summary>
    public static BlockCoord? Spot(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        if (House(town) is { } b && ReferenceEquals(b, town.Site)
            && world.Api.ModLoader.GetModSystem<VintageTownsModSystem>().SiteWork?.HasWork(town) != false) return null;
        foreach (var c in Cells(town))
        {
            var p = new BlockPos(c.X, c.Y, c.Z);
            if (ba.GetChunkAtBlockPos(p) == null) return null;
            if (ba.GetBlock(p).Replaceable >= 6000 && ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]) return c;
        }
        return null;
    }

    /// <summary>A fire, oven or quern set down outside before there was a kitchen is brought in, once it stands empty.</summary>
    public static void MoveIn(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        bool Loaded(BlockCoord c) => ba.GetChunkAtBlockPos(new BlockPos(c.X, c.Y, c.Z)) != null;
        bool Move(BlockCoord? at, System.Func<BlockPos, bool> empty, System.Action<BlockCoord> put)
        {
            if (at is not { } old || !Loaded(old) || Holds(town, old) || Spot(world, town) is not { } spot) return false;
            var from = new BlockPos(old.X, old.Y, old.Z);
            if (!empty(from)) return false;
            int id = ba.GetBlock(from).BlockId;
            ba.SetBlock(0, from);
            ba.SetBlock(id, new BlockPos(spot.X, spot.Y, spot.Z));
            put(spot);
            world.Logger.Notification("[VintageTowns] {0}: moved into the kitchen at {1}", town.Name, spot);
            return true;
        }
        Move(town.Firepit, p => ba.GetBlockEntity(p) is BlockEntityFirepit f && !f.IsBurning && f.inputSlot.Empty && f.outputSlot.Empty && f.fuelSlot.Empty,
            spot => town.Firepit = spot);
        Move(town.Oven, p => ba.GetBlockEntity(p) is BlockEntityOven o && !o.IsBurning && o.FuelSlot.Empty && town.Oven is { } at && !BakeWork.Holding(world, at),
            spot => town.Oven = spot);
        Move(town.Quern, p => ba.GetBlockEntity(p) is BlockEntityContainer q && q.Inventory.All(s => s.Empty), spot => town.Quern = spot);
    }
}
