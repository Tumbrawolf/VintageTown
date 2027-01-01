using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// What goes in the yards of the work buildings (decision 615): the forge and anvil under the smithy's roof, the charcoal pit in the
/// lumberyard. (The bees have the farmhouse's yard: see BeeWork.)
/// </summary>
public static class YardWork
{
    /// <summary>The yard of a building that stands, or null.</summary>
    public static (RectData yard, int level)? Of(TownData town, Core.Building.Design design) =>
        town.Standing().FirstOrDefault(b => b.Building == design.Key && b.Level != 0 && b.Yard != null) is { } b ? (b.Yard!, b.Level) : null;

    public static bool In(RectData r, BlockCoord c) => c.X >= r.X && c.X < r.X + r.Width && c.Z >= r.Z && c.Z < r.Z + r.Depth;

    /// <summary>A free place inside a yard, clear of its corner posts and its edge.</summary>
    public static BlockCoord? Spot(IWorldAccessor world, TownData town, Core.Building.Design design)
    {
        if (Of(town, design) is not var (yard, _)) return null;
        var ba = world.BlockAccessor;
        for (int z = yard.Z + 1; z < yard.Z + yard.Depth - 1; z += 2)
            for (int x = yard.X + 1; x < yard.X + yard.Width - 1; x += 2)
            {
                var p = new BlockPos(x, 0, z);
                if (ba.GetChunkAtBlockPos(p) == null) return null;
                p.Y = Ground(world, town, design, x, z) + 1;
                if (ba.GetBlock(p).Replaceable >= 6000 && ba.GetBlock(p, BlockLayersAccess.Fluid).Id == 0 && ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index])
                    return new BlockCoord(x, p.Y, z);
            }
        return null;
    }

    /// <summary>The ground's top block in a yard: the floor under a roofed one, whatever lies there in an open one.</summary>
    private static int Ground(IWorldAccessor world, TownData town, Core.Building.Design design, int x, int z)
    {
        int level = Of(town, design)!.Value.level;
        if (design.Covered) return level;
        var ba = world.BlockAccessor;
        var p = new BlockPos(x, level + 3, z);
        while (p.Y > level - 3 && !ba.GetBlock(p).SideSolid[BlockFacing.UP.Index]) p.Y--;
        return p.Y;
    }

    /// <summary>A forge or anvil set down before there was a smithy is brought under its roof, once it stands idle and empty.</summary>
    public static void MoveIn(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        var smithy = Core.Building.Design.Smithy;
        if (Of(town, smithy) is not var (yard, _)) return;
        void Move(BlockCoord? at, System.Func<BlockPos, bool> empty, System.Action<BlockCoord> put)
        {
            if (at is not { } old || In(yard, old) || ba.GetChunkAtBlockPos(new BlockPos(old.X, old.Y, old.Z)) == null) return;
            var from = new BlockPos(old.X, old.Y, old.Z);
            if (!empty(from) || Spot(world, town, smithy) is not { } spot) return;
            int id = ba.GetBlock(from).BlockId;
            ba.SetBlock(0, from);
            ba.SetBlock(id, new BlockPos(spot.X, spot.Y, spot.Z));
            put(spot);
            world.Logger.Notification("[VintageTowns] {0}: moved into the smithy yard at {1}", town.Name, spot);
        }
        Move(town.Forge, p => ba.GetBlockEntity(p) is BlockEntityFirepit f && !f.IsBurning && f.inputSlot.Empty && f.outputSlot.Empty && f.fuelSlot.Empty,
            spot => town.Forge = spot);
        Move(town.Anvil, p => ba.GetBlockEntity(p) is BlockEntityAnvil { WorkItemStack: null }, spot => town.Anvil = spot);
    }
}
