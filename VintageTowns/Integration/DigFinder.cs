using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>Finds soil to dig in a town's digging areas (decision 389): the top soil block of each column, never next to water or under anything.</summary>
public record DigSpot(BlockPos Pos, bool Ladder, int Wall);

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

    // Forest floor too: it gives soil, and the planner counts it as soil when it picks a pit
    public static bool IsSoil(Block b) => b.Code?.Domain == "game" && (b.Code.Path.StartsWith("soil-") || b.Code.Path.StartsWith("forestfloor-"));

    private bool IsOpenAbove(IBlockAccessor ba, BlockPos pos)
    {
        var up = ba.GetBlock(pos.UpCopy());
        return up.Id == 0 || up.Climbable || up.BlockMaterial is EnumBlockMaterial.Plant or EnumBlockMaterial.Leaves || up.CollisionBoxes == null || up.CollisionBoxes.Length == 0;   // a ladder above is our own, from the layer before
    }

    /// <summary>Whether this block can be dug now: soil with open air over it, and no water in it or beside it (it would flood the pit).</summary>
    public bool CanDig(BlockPos pos)
    {
        var ba = world.BlockAccessor;
        if (ba.GetChunkAtBlockPos(pos) == null) return false;
        if (!IsSoil(ba.GetBlock(pos)) || !IsOpenAbove(ba, pos)) return false;
        if (!ba.GetBlock(pos.DownCopy()).SideSolid[BlockFacing.UP.Index]) return false;   // a hollow under it: the digger could fall in
        foreach (var f in new[] { BlockFacing.NORTH, BlockFacing.EAST, BlockFacing.SOUTH, BlockFacing.WEST, BlockFacing.UP, BlockFacing.DOWN })
            if (ba.GetBlock(pos.AddCopy(f), BlockLayersAccess.Fluid).Id != 0) return false;
        return true;
    }

    /// <summary>Why the columns of an area cannot be dug, counted by reason, for the log.</summary>
    public string WhyNot(WorkArea area)
    {
        var ba = world.BlockAccessor;
        int notSoil = 0, covered = 0, hollow = 0, wet = 0, deep = 0, lowY = int.MaxValue, highY = 0;
        string? other = null;
        for (int x = area.MinX; x <= area.MaxX; x++)
            for (int z = area.MinZ; z <= area.MaxZ; z++)
            {
                var pos = new BlockPos(x, Surface(ba, x, z).y, z);
                lowY = System.Math.Min(lowY, pos.Y);
                highY = System.Math.Max(highY, pos.Y);
                if (CanDig(pos)) { deep++; continue; }
                if (!IsSoil(ba.GetBlock(pos))) { notSoil++; other ??= ba.GetBlock(pos).Code?.Path; }
                else if (!IsOpenAbove(ba, pos)) covered++;
                else if (!ba.GetBlock(pos.DownCopy()).SideSolid[BlockFacing.UP.Index]) hollow++;
                else wet++;
            }
        return $"{notSoil} not soil{(other == null ? "" : " such as " + other)}, {covered} covered, {hollow} over a hollow, {wet} by water, {deep} below the ladders' reach; ground from y {lowY} to {highY}, corners at {area.CornerA.Y} and {area.CornerB.Y}";
    }

    /// <summary>Every column of the town's digging areas that has diggable soil on top, with the height of that soil.</summary>
    /// <param name="ladders">Whether ladders are at hand: without them the site goes only one deep (a pit that can be stepped out of) and the ladder spots are left alone.</param>
    public List<(DigColumn col, int floorY)> Columns(TownData town, bool ladders)
    {
        var ba = world.BlockAccessor;
        var result = new List<(DigColumn, int)>();
        foreach (var area in WorkAreas.Pair(town.Markers, WorkAreas.Digging).areas)
        {
            int low = System.Math.Min(area.CornerA.Y, area.CornerB.Y);
            // The ladders go along the edge facing the town (decision 395): inside the pit, against the soil outside the area
            double cx = (area.MinX + area.MaxX + 1) / 2.0, cz = (area.MinZ + area.MaxZ + 1) / 2.0;
            bool alongX = System.Math.Abs(town.Center.X - cx) >= System.Math.Abs(town.Center.Z - cz);   // the pit's edge faces east or west
            int edgeX = town.Center.X < cx ? area.MinX : area.MaxX, edgeZ = town.Center.Z < cz ? area.MinZ : area.MaxZ;
            int wall = alongX ? (town.Center.X < cx ? 3 : 1) : (town.Center.Z < cz ? 0 : 2);
            var ladderSpots = new HashSet<(int, int)>();
            if (alongX) foreach (int o in Digging.LadderOffsets(area.Depth)) ladderSpots.Add((edgeX, area.MinZ + o));
            else foreach (int o in Digging.LadderOffsets(area.Width)) ladderSpots.Add((area.MinX + o, edgeZ));

            int? lowest = null;
            foreach (var (lx, lz) in ladderSpots)
                if (Surface(ba, lx, lz).ladderY is { } l && (lowest == null || l < lowest)) lowest = l;
            int floor = Digging.FloorY(low, lowest);

            for (int x = area.MinX; x <= area.MaxX; x++)
                for (int z = area.MinZ; z <= area.MaxZ; z++)
                {
                    bool ladder = ladderSpots.Contains((x, z));
                    if (ladder && !ladders) continue;
                    int y = Surface(ba, x, z).y;
                    // A ladder spot on ground a block lower than the floor still counts: with no ladder there yet, the floor would never move
                    int lowestAllowed = ladder ? floor - 1 : floor;
                    if (y < lowestAllowed) continue;
                    var pos = new BlockPos(x, y, z);
                    if (!CanDig(pos)) continue;
                    if (ladder && !WallHolds(pos, wall)) continue;   // nothing to hang a ladder on here
                    result.Add((new DigColumn(x, z, y, lowestAllowed, ladder, ladder ? wall : -1), floor));
                }
        }
        return result;
    }

    /// <summary>The top of what stands in a column, down past air, plants and ladders, and the lowest ladder passed on the way.</summary>
    private static (int y, int? ladderY) Surface(IBlockAccessor ba, int x, int z)
    {
        var p = new BlockPos(x, 1, z);
        p.Y = ba.GetRainMapHeightAt(x, z);
        // Rain falls past a ladder, so the height starts under any that hang here: up to the top one first
        while (IsLadderBlock(ba.GetBlock(p.UpCopy()))) p.Y++;
        int? ladderY = null;
        while (p.Y > 1)
        {
            var b = ba.GetBlock(p);
            if (IsLadderBlock(b)) ladderY = p.Y;
            else if (b.Id != 0 && b.CollisionBoxes is { Length: > 0 }) break;
            p.Y--;
        }
        return (p.Y, ladderY);
    }

    private static readonly BlockFacing[] Sides = { BlockFacing.NORTH, BlockFacing.EAST, BlockFacing.SOUTH, BlockFacing.WEST };

    /// <summary>Whether the block on the given side (0 north, 1 east, 2 south, 3 west) is solid, so a ladder can hang on it.</summary>
    public bool WallHolds(BlockPos pos, int side)
    {
        var ba = world.BlockAccessor;
        var wall = ba.GetBlock(pos.AddCopy(Sides[side]));
        return wall.Id != 0 && wall.SideSolid[Sides[side].Opposite.Index] && ba.GetBlock(pos.AddCopy(Sides[side]), BlockLayersAccess.Fluid).Id == 0;
    }

    /// <summary>The next dig spot for this digger, reserved for them. Null if the site is done, or none is marked.</summary>
    public DigSpot? Find(TownData town, string owner, Vec3d from, bool ladders, out string reason)
    {
        if (WorkAreas.Pair(town.Markers, WorkAreas.Digging).areas.Count == 0) { reason = "no digging area: mark one with two digging markers"; return null; }
        var cols = Columns(town, ladders);
        if (cols.Count == 0)
        {
            reason = ladders ? "nothing left to dig in the digging area (soil is gone, or rock, water or a hollow is in the way, or no ladder reaches further)"
                : "nothing more to dig one deep; deeper needs ladders (order ladder: seven sticks make three)";
            return null;
        }
        long now = world.ElapsedMilliseconds;
        int floor = cols.Min(c => c.floorY);
        var pick = Digging.Next(cols.Select(c => c.col), floor, from.X, from.Z,
            c => reservations.IsTakenByOther(KeyOf(new BlockPos(c.X, c.TopY, c.Z)), owner, now));
        if (pick == null) { reason = "the rest of the digging area is taken, underfoot"; return null; }
        var pos = new BlockPos(pick.X, pick.TopY, pick.Z);
        reservations.TryReserve(KeyOf(pos), owner, now, ReserveMs);
        reason = "";
        return new DigSpot(pos, pick.Ladder, pick.Wall);
    }

    /// <summary>Whether the bag or storage holds a ladder.</summary>
    public static bool IsLadder(ItemStack? s) => s?.Block != null && s.Collectible.Code.Path.StartsWith("ladder-");

    /// <summary>
    /// Hangs a ladder from the stack in the cell just dug, on the wall at the given side. The variant is picked from the ladder's own
    /// collision box, which lies against the wall it is on. Returns whether it was placed.
    /// </summary>
    public bool PlaceLadder(BlockPos pos, int wallSide, ItemStack ladder) => PlaceLadder(pos, wallSide, ladder, out _);

    /// <summary>As above, saying what stood in the way.</summary>
    public bool PlaceLadder(BlockPos pos, int wallSide, ItemStack ladder, out string why)
    {
        var ba = world.BlockAccessor;
        why = "";
        if (ba.GetBlock(pos) is { Id: not 0 } there) { why = $"{there.Code.Path} is in the way"; return false; }
        if (!WallHolds(pos, wallSide)) { why = $"the wall of {ba.GetBlock(pos.AddCopy(Sides[wallSide])).Code.Path} will not hold one"; return false; }
        foreach (var side in new[] { "north", "east", "south", "west" })
        {
            var variant = world.GetBlock(ladder.Block.CodeWithVariant("side", side));
            var box = variant?.CollisionBoxes?.FirstOrDefault();
            if (box == null) continue;
            int face = box.Z1 <= 0.01 && box.Z2 < 0.5 ? 0 : box.Z2 >= 0.99 && box.Z1 > 0.5 ? 2 : box.X1 <= 0.01 && box.X2 < 0.5 ? 3 : box.X2 >= 0.99 && box.X1 > 0.5 ? 1 : -1;
            if (face != wallSide) continue;
            ba.SetBlock(variant!.BlockId, pos);
            return true;
        }
        why = $"no {ladder.Collectible.Code.Path} faces that wall";
        return false;
    }

    public static bool IsLadderBlock(Block b) => b.Code?.Path.StartsWith("ladder-") == true;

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
