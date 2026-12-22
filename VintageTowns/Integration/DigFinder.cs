using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>Finds soil to dig in a town's digging areas (decision 389): the top soil block of each column, never next to water or under anything.</summary>
public class DigFinder
{
    private readonly IWorldAccessor world;
    private readonly Reservations reservations;
    private const long ReserveMs = 20_000;

    public DigFinder(IWorldAccessor world, Reservations reservations)
    {
        this.world = world;
        this.reservations = reservations;
    }

    public static string KeyOf(BlockPos p) => $"dig:{p.X},{p.Y},{p.Z}";

    public static bool IsSoil(Block b) => b.Code?.Domain == "game" && b.Code.Path.StartsWith("soil-");

    private bool IsOpenAbove(IBlockAccessor ba, BlockPos pos)
    {
        var up = ba.GetBlock(pos.UpCopy());
        return up.Id == 0 || up.BlockMaterial is EnumBlockMaterial.Plant or EnumBlockMaterial.Leaves || up.CollisionBoxes == null || up.CollisionBoxes.Length == 0;
    }

    /// <summary>Whether this block can be dug now: soil with open air over it, and no water in it or beside it (it would flood the pit).</summary>
    public bool CanDig(BlockPos pos)
    {
        var ba = world.BlockAccessor;
        if (ba.GetChunkAtBlockPos(pos) == null) return false;
        if (!IsSoil(ba.GetBlock(pos)) || !IsOpenAbove(ba, pos)) return false;
        foreach (var f in new[] { BlockFacing.NORTH, BlockFacing.EAST, BlockFacing.SOUTH, BlockFacing.WEST, BlockFacing.UP, BlockFacing.DOWN })
            if (ba.GetBlock(pos.AddCopy(f), BlockLayersAccess.Fluid).Id != 0) return false;
        return true;
    }

    /// <summary>Every column of the town's digging areas that has diggable soil on top, with the height of that soil.</summary>
    public List<(DigColumn col, int floorY)> Columns(TownData town)
    {
        var ba = world.BlockAccessor;
        var result = new List<(DigColumn, int)>();
        foreach (var area in WorkAreas.Pair(town.Markers, WorkAreas.Digging).areas)
        {
            int low = System.Math.Min(area.CornerA.Y, area.CornerB.Y);

            // The exit stair runs in from the side facing the town, along the middle of that side
            double cx = (area.MinX + area.MaxX + 1) / 2.0, cz = (area.MinZ + area.MaxZ + 1) / 2.0;
            bool alongX = System.Math.Abs(town.Center.X - cx) >= System.Math.Abs(town.Center.Z - cz);
            int depth = Digging.DepthFor(alongX ? area.Width : area.Depth);
            int edgeX = town.Center.X < cx ? area.MinX : area.MaxX, edgeZ = town.Center.Z < cz ? area.MinZ : area.MaxZ;
            int stairZ = (area.MinZ + area.MaxZ) / 2, stairX = (area.MinX + area.MaxX) / 2;
            int floor = Digging.FloorY(low, depth);

            for (int x = area.MinX; x <= area.MaxX; x++)
                for (int z = area.MinZ; z <= area.MaxZ; z++)
                {
                    int columnFloor = alongX
                        ? (z == stairZ ? Digging.StairFloorY(low, depth, System.Math.Abs(x - edgeX)) : floor)
                        : (x == stairX ? Digging.StairFloorY(low, depth, System.Math.Abs(z - edgeZ)) : floor);
                    int top = ba.GetRainMapHeightAt(x, z);
                    for (int y = top; y >= top - 1; y--)
                    {
                        if (y < columnFloor) break;
                        if (!CanDig(new BlockPos(x, y, z))) continue;
                        result.Add((new DigColumn(x, z, y, columnFloor), floor));
                        break;
                    }
                }
        }
        return result;
    }

    /// <summary>The next soil block for this digger, reserved for them. Null if the site is done, or none is marked.</summary>
    public BlockPos? Find(TownData town, string owner, Vec3d from, out string reason)
    {
        var cols = Columns(town);
        if (WorkAreas.Pair(town.Markers, WorkAreas.Digging).areas.Count == 0) { reason = "no digging area: mark one with two digging markers"; return null; }
        if (cols.Count == 0) { reason = "nothing left to dig in the digging area (soil is gone, or down to the depth limit, or next to water)"; return null; }
        long now = world.ElapsedMilliseconds;
        int floor = cols.Min(c => c.floorY);
        var pick = Digging.Next(cols.Select(c => c.col), floor, from.X, from.Z,
            c => reservations.IsTakenByOther(KeyOf(new BlockPos(c.X, c.TopY, c.Z)), owner, now));
        if (pick == null) { reason = "the rest of the digging area is taken, underfoot or at the depth limit"; return null; }
        var pos = new BlockPos(pick.X, pick.TopY, pick.Z);
        reservations.TryReserve(KeyOf(pos), owner, now, ReserveMs);
        reason = "";
        return pos;
    }

    public void Release(BlockPos pos, string owner) => reservations.Release(KeyOf(pos), owner);

    /// <summary>What digging this block yields: the game's own drops when they can be had without a player, else the block's plain soil.</summary>
    public ItemStack[] DropsOf(BlockPos pos)
    {
        var ba = world.BlockAccessor;
        var block = ba.GetBlock(pos);
        try
        {
            var drops = block.GetDrops(world, pos, null!, 1f);
            if (drops is { Length: > 0 }) return drops;
        }
        catch { /* falls back below: the game's drops assume a player */ }
        var plain = world.GetBlock(block.CodeWithVariant("grasscoverage", "none")) ?? block;
        return new[] { new ItemStack(plain) };
    }
}
