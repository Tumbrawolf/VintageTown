using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>A place where a pit's fence or gate is still to go: the ground it stands on, the game's shape for it, and how many blocks
/// the column still wants.</summary>
public record FencePost(BlockPos Ground, string Shape, bool Gate, int Count = 1);

/// <summary>Fences and a gate round every hole the town has dug (decision 463) and every field (decision 480), read from the world so nothing is saved.</summary>
public static class PitFence
{
    public static bool IsGate(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("roughhewnfencegate-");
    public static bool IsFence(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("roughhewnfence-");

    /// <summary>A pit's fence stands this many above the highest ground it runs over (decision 483). A field's is one.</summary>
    private const int PitHigh = 2;

    /// <summary>What still has to be put up. A ring's posts wait for its gate, so nobody is shut in.</summary>
    public static List<FencePost> Missing(IBlockAccessor ba, TownData town, GameIds ids)
    {
        var pits = town.PitStores.Select(p => (p.MinX, p.MinZ, p.MaxX, p.MaxZ))
            .Concat(WorkAreas.Pair(town.Markers, WorkAreas.Digging).areas.Select(a => (a.MinX, a.MinZ, a.MaxX, a.MaxZ)))
            .Concat(town.PitFields.Select(p => (p.MinX, p.MinZ, p.MaxX, p.MaxZ)))
            .ToList();
        int holes = pits.Count;
        pits.AddRange(WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas.Select(a => (a.MinX, a.MinZ, a.MaxX, a.MaxZ)));
        var taken = new HashSet<(int, int)>();   // fields side by side share a line of fence
        var result = new List<FencePost>();
        for (int i = 0; i < pits.Count; i++)
        {
            var (minX, minZ, maxX, maxZ) = pits[i];
            if (PitWork.Rim(ba, minX, minZ, maxX, maxZ) is not { } rim) continue;
            bool sunk = Sunk(ba, minX, minZ, maxX, maxZ, rim);
            if (i < holes && !sunk) continue;
            bool pit = i < holes || sunk;
            int reach = pit ? 4 : 2;   // how far the ground may stand off the rim and still carry the line
            var line = new List<(BlockPos ground, string shape, bool gate)>();
            foreach (var (x, z, shape, gate) in PitPlan.Fence(minX, minZ, maxX, maxZ, town.Center.X, town.Center.Z, sunk ? PitPlan.FenceOut : 1))
            {
                if (pits.Any(o => x >= o.MinX && x <= o.MaxX && z >= o.MinZ && z <= o.MaxZ)) continue;   // another pit there
                if (!taken.Add((x, z))) continue;
                if (PitWork.GroundAt(ba, x, z) is not { } y || System.Math.Abs(y - rim) > reach) continue;
                var ground = new BlockPos(x, y, z);
                if (ids.IsBlockIn("roadBlocks", ba.GetBlock(ground)) || ba.GetBlock(ground.UpCopy(), BlockLayersAccess.Fluid).Id != 0) continue;   // the road stays open
                line.Add((ground, shape, gate));
            }
            if (line.Count == 0) continue;

            // Level along the top: up to the highest ground on the line, and at least two high there
            int top = line.Max(l => l.ground.Y) + PitHigh;
            var posts = new List<FencePost>();
            bool gateless = false;
            foreach (var (ground, shape, gate) in line)
            {
                // The gate is one high, with room above it to walk through
                int high = gate || !pit ? 1 : top - ground.Y, missing = 0;
                for (int up = 1; up <= high; up++)
                {
                    var there = ba.GetBlock(ground.UpCopy(up));
                    if (there.Code?.Path.StartsWith("roughhewnfence") == true) continue;   // up already
                    if (!RoadWork.Clearable(there) || there.Code?.Path.StartsWith("torch") == true) break;
                    missing++;
                }
                if (missing == 0) continue;
                posts.Add(new FencePost(ground, shape, gate, missing));
                gateless |= gate;
            }
            result.AddRange(gateless ? posts.Where(p => p.Gate) : posts);
        }
        return result;
    }

    private static bool Sunk(IBlockAccessor ba, int minX, int minZ, int maxX, int maxZ, int rim)
    {
        for (int x = minX; x <= maxX; x++)
            for (int z = minZ; z <= maxZ; z++)
                if (PitWork.GroundAt(ba, x, z) <= rim - 2) return true;
        return false;
    }
}
