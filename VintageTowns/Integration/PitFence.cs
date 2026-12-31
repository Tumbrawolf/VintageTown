using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>A place where a pit's fence or gate is still to go: the ground it stands on, the game's shape for it, how many blocks
/// the column still wants, and how much packed earth the ground needs first.</summary>
public record FencePost(BlockPos Ground, string Shape, bool Gate, int Count = 1, int Fill = 0, bool Door = false, Facing Outward = Facing.North, int? Step = null);

/// <summary>One column of a fence line: its ground, and the height the whole line's ground is levelled to.</summary>
public record FenceColumn(BlockPos Ground, string Shape, bool Gate, int Level, bool Hung = false, Facing Outward = Facing.North)
{
    /// <summary>Under a tall bank the way through is a door, with the bank and the fence carried on over it (decision 493).</summary>
    public bool Door => Gate && (Hung || Level - Ground.Y >= PitFence.DoorFrom);

    /// <summary>The gate stays on the ground as it is, so there is always a way through.</summary>
    public int Fill => Gate ? 0 : System.Math.Max(0, Level - Ground.Y);
}

/// <summary>
/// Fences and a gate round every hole the town has dug (decision 463) and every field (decision 480), read from the world so nothing
/// is saved. Low ground on the line is made up with packed earth and the fence stands two high on top (decision 492).
/// </summary>
public static class PitFence
{
    private const int High = 2;

    /// <summary>A bank this high or higher is passed by a door rather than a gate.</summary>
    public const int DoorFrom = 3;

    public static bool IsDoor(ItemStack? s) => s?.Collectible?.Code is { Domain: "game", Path: "door-crude" };

    public static bool IsGate(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("roughhewnfencegate-");
    public static bool IsFence(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("roughhewnfence-");

    /// <summary>Every fence line the town wants, column by column.</summary>
    public static List<List<FenceColumn>> Lines(IBlockAccessor ba, TownData town)
    {
        var pits = town.PitStores.Select(p => (p.MinX, p.MinZ, p.MaxX, p.MaxZ))
            .Concat(town.Quarries.Select(q => (q.MinX, q.MinZ, q.MaxX, q.MaxZ)))
            .Concat(town.Pen is { InPit: true } sunk ? new[] { (sunk.MinX, sunk.MinZ, sunk.MaxX, sunk.MaxZ) } : System.Array.Empty<(int MinX, int MinZ, int MaxX, int MaxZ)>())
            .Concat(WorkAreas.Pair(town.Markers, WorkAreas.Digging).areas.Select(a => (a.MinX, a.MinZ, a.MaxX, a.MaxZ)))
            .Concat(town.PitFields.Concat(town.PitReeds).Select(p => (p.MinX, p.MinZ, p.MaxX, p.MaxZ)))
            .ToList();
        int holes = pits.Count;
        if (town.Pen is { InPit: false } yard) pits.Add((yard.MinX, yard.MinZ, yard.MaxX, yard.MaxZ));
        // A field in an old pit is already ringed as a pit: a second ring a block inside stood gate behind gate (decision 503)
        pits.AddRange(WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas
            .Where(a => !town.PitFields.Any(p => a.MinX <= p.MaxX && a.MaxX >= p.MinX && a.MinZ <= p.MaxZ && a.MaxZ >= p.MinZ))
            .Select(a => (a.MinX, a.MinZ, a.MaxX, a.MaxZ)));
        var roads = town.Layout is { Valid: true } data ? TownLayout.FromData(data) : null;
        var taken = new HashSet<(int, int)>();   // fields side by side share a line of fence
        var result = new List<List<FenceColumn>>();
        for (int i = 0; i < pits.Count; i++)
        {
            var (minX, minZ, maxX, maxZ) = pits[i];
            if (PitWork.Rim(ba, minX, minZ, maxX, maxZ) is not { } rim) continue;
            bool hole = i < holes;
            if (hole && !Sunk(ba, minX, minZ, maxX, maxZ, rim)) continue;
            int reach = hole ? 4 : 2;   // how far the ground may stand off the rim and still carry the line
            var line = new List<(BlockPos ground, string shape, bool gate, bool hung)>();
            foreach (var (x, z, shape, gate) in PitPlan.Fence(minX, minZ, maxX, maxZ, town.Center.X, town.Center.Z, hole ? PitPlan.FenceOut : 1))
            {
                if (pits.Any(o => x >= o.MinX && x <= o.MaxX && z >= o.MinZ && z <= o.MaxZ)) continue;   // another pit there
                if (roads != null && (roads.Square.Contains(x, z) || roads.RoadArms.Any(r => r.Contains(x, z)))) continue;   // the road stays open
                if (!taken.Add((x, z))) continue;
                if (PitWork.GroundAt(ba, x, z) is not { } y) continue;
                // A door already hung says where the ground is: what is over it is the bank carried across
                bool hung = false;
                if (gate)
                    for (int d = y + 3; d > 1 && d > y - 10; d--)
                        if (ba.GetBlock(new BlockPos(x, d, z)).Code?.Path.StartsWith("door-") == true) { y = d - 1; hung = true; break; }
                if (System.Math.Abs(y - rim) > reach) continue;
                var ground = new BlockPos(x, y, z);
                if (ba.GetBlock(ground).Code?.Path.StartsWith("stonepath") == true || ba.GetBlock(ground.UpCopy(), BlockLayersAccess.Fluid).Id != 0) continue;
                line.Add((ground, shape, gate, hung));
            }
            if (line.Count == 0) continue;
            int level = line.Max(l => l.ground.Y);
            result.Add(line.Select(l => new FenceColumn(l.ground, l.shape, l.gate, level, l.hung,
                l.ground.X < minX ? Facing.West : l.ground.X > maxX ? Facing.East : l.ground.Z < minZ ? Facing.North : Facing.South)).ToList());
        }
        return result;
    }

    /// <summary>What still has to be put up. A ring's posts wait for its gate, so nobody is shut in.</summary>
    public static List<FencePost> Missing(IBlockAccessor ba, TownData town)
    {
        var result = new List<FencePost>();
        foreach (var line in Lines(ba, town))
        {
            var posts = new List<FencePost>();
            bool gateless = false;
            foreach (var column in line)
            {
                var c = column;
                if (c.Door)
                {
                    if (!c.Hung)
                    {
                        if (RoadWork.Clearable(ba.GetBlock(c.Ground.UpCopy())) && RoadWork.Clearable(ba.GetBlock(c.Ground.UpCopy(2))))
                        {
                            posts.Add(new FencePost(c.Ground, c.Shape, true, 1, 0, true, c.Outward));
                            gateless = true;
                        }
                        continue;
                    }
                    // Over the door: the bank first, from the top of the door, then the fence on it like any other column
                    var over = c.Ground.UpCopy(2);
                    int lintel = over.Y;
                    while (lintel < c.Level && ba.GetBlock(new BlockPos(over.X, lintel + 1, over.Z)).Code?.Path == "packeddirt") lintel++;
                    var top = new BlockPos(over.X, lintel, over.Z);
                    string across = c.Shape == "w" ? "ns" : "ew";
                    if (lintel < c.Level) { posts.Add(new FencePost(top, across, false, 0, c.Level - lintel)); continue; }
                    c = c with { Ground = top, Shape = across, Gate = false, Hung = false };
                }
                int high = c.Gate ? 1 : High, missing = 0;
                for (int up = 1; up <= high; up++)
                {
                    var there = ba.GetBlock(c.Ground.UpCopy(up));
                    if (there.Code?.Path.StartsWith("roughhewnfence") == true) continue;   // up already
                    if (!RoadWork.Clearable(there) || TorchWork.IsAnyTorch(there)) break;
                    missing++;
                }
                if (missing == 0 && c.Fill == 0) continue;
                posts.Add(new FencePost(c.Ground, c.Shape, c.Gate, missing, c.Fill));
                gateless |= c.Gate && missing > 0;
            }
            foreach (var door in line.Where(c => c.Door)) posts.AddRange(Steps(ba, door));
            // Earth can go down at once: the gate's own column is never filled
            result.AddRange(gateless ? posts.Where(p => p.Gate || p.Fill > 0 || p.Step != null) : posts);
        }
        return result;
    }

    /// <summary>The ground each side of a door must be level with its foot, with room to stand (decision 497).</summary>
    private static IEnumerable<FencePost> Steps(IBlockAccessor ba, FenceColumn door)
    {
        var (dx, dz) = door.Outward == Facing.West ? (-1, 0) : door.Outward == Facing.East ? (1, 0) : door.Outward == Facing.North ? (0, -1) : (0, 1);
        int foot = door.Ground.Y;
        foreach (int way in new[] { -1, 1 })
        {
            int x = door.Ground.X + dx * way, z = door.Ground.Z + dz * way;
            if (PitWork.GroundAt(ba, x, z) is not { } y || System.Math.Abs(y - foot) > 4) continue;
            if (ba.GetBlock(new BlockPos(x, y, z), BlockLayersAccess.Fluid).Id != 0 || ba.GetBlock(new BlockPos(x, y, z)).Code?.Path.StartsWith("stonepath") == true) continue;
            bool blocked = false;
            for (int up = 1; up <= 2; up++)
            {
                var b = ba.GetBlock(new BlockPos(x, foot + up, z));
                blocked |= b.Id != 0 && y <= foot && RoadWork.Clearable(b) && !TorchWork.IsAnyTorch(b);
            }
            if (y == foot && !blocked) continue;
            // Rock or a wall in the way is left: nobody is sent to a job they cannot do
            bool stuck = false;
            for (int at = foot + 1; at <= System.Math.Max(y, foot + 2); at++)
            {
                var b = ba.GetBlock(new BlockPos(x, at, z));
                stuck |= !(RoadWork.Clearable(b) || RoadWork.Paveable(b) || b.Code is { Domain: "game", Path: "packeddirt" });
            }
            if (stuck) continue;
            yield return new FencePost(new BlockPos(x, y, z), "", false, 0, Step: foot);
        }
    }

    private static bool Sunk(IBlockAccessor ba, int minX, int minZ, int maxX, int maxZ, int rim)
    {
        for (int x = minX; x <= maxX; x++)
            for (int z = minZ; z <= maxZ; z++)
                if (PitWork.GroundAt(ba, x, z) <= rim - 2) return true;
        return false;
    }
}
