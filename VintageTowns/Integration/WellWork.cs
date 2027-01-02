using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// The well in the square (decision 638). It goes up once, free, on level clear ground near the middle, and gives the town its water
/// whether or not there is any near by.
/// </summary>
public static class WellWork
{
    private const long LookAgainMs = 5 * 60_000;
    private const int LooksForSquareHeight = 12;
    private static readonly Dictionary<string, long> lookAfter = new();
    private static readonly Dictionary<string, int> looks = new();

    public static void Run(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        var ba = api.World.BlockAccessor;
        if (api.World.GetBlock(new AssetLocation("game:water-still-7")) is not { } water) return;
        foreach (var had in town.Wells())   // a well that has run dry is filled again
        {
            var at = new BlockPos(had.X, had.Y, had.Z);
            if (ba.GetChunkAtBlockPos(at) != null && ba.GetBlock(at).Id == 0 && ba.GetBlock(at, BlockLayersAccess.Fluid).Id == 0)
                ba.SetBlock(water.BlockId, at, BlockLayersAccess.Fluid);
        }
        if (town.Well != null)
        {
            if (mod.Config.JunctionWells) AtJunction(api, mod, town, water);
            return;
        }
        if (!mod.Config.CentralWell) return;
        long now = api.World.ElapsedMilliseconds;
        if (lookAfter.TryGetValue(town.Id, out var wait) && now < wait) return;
        lookAfter[town.Id] = now + LookAgainMs;

        var layout = town.Layout is { Valid: true } data ? TownLayout.FromData(data) : null;
        var square = layout?.Square ?? new Rect(town.Center.X - 12, town.Center.Z - 12, 25, 25);
        // Ground already at the square's own height first, so the levelling round the well never leaves it on a step. A square that
        // can't be brought to height anywhere still gets its well after an hour of looking
        int? wanted = town.Layout is { Valid: true } levels ? levels.SquareLevel : null;
        looks[town.Id] = looks.GetValueOrDefault(town.Id) + 1;
        if (looks[town.Id] > LooksForSquareHeight) wanted = null;
        foreach (var (x, z) in WellPlan.Spots(square, layout?.RoadArms?.ToList() ?? new List<Rect>()))
        {
            if (Level(api.World, x, z) is not { } y || wanted != null && y != wanted) continue;
            Put(api, water, x, y, z);
            town.Well = new BlockCoord(x, y, z);
            mod.Roads?.Invalidate(town);
            TownRegistry.Record(town, api.World.Calendar.TotalDays, "The town put a well in the square.");
            api.Logger.Notification("[VintageTowns] {0} put up a well at {1}", town.Name, town.Well);
            return;
        }
    }

    private static void Put(ICoreServerAPI api, Block water, int x, int y, int z)
    {
        var ba = api.World.BlockAccessor;
        foreach (var (dx, dy, dz, code) in WellPlan.Blocks())
            if (api.World.GetBlock(new AssetLocation("game", code)) is { } block) ba.SetBlock(block.BlockId, new BlockPos(x + dx, y + dy, z + dz));
            else api.Logger.Warning("[VintageTowns] The well wants a block the game does not have: {0}", code);
        var middle = new BlockPos(x, y, z);
        for (int up = 0; up <= 3; up++) ba.SetBlock(0, middle.UpCopy(up));
        ba.SetBlock(water.BlockId, middle, BlockLayersAccess.Fluid);
    }

    /// <summary>One more well, beside a junction whose road is paved and that has none near (decision 652).</summary>
    private static void AtJunction(ICoreServerAPI api, VintageTownsModSystem mod, TownData town, Block water)
    {
        long now = api.World.ElapsedMilliseconds;
        if (lookAfter.TryGetValue(town.Id, out var wait) && now < wait) return;
        lookAfter[town.Id] = now + LookAgainMs;
        if (town.Layout is not { Valid: true } data) return;
        var layout = TownLayout.FromData(data);
        var ba = api.World.BlockAccessor;
        var keepOff = layout.Lots.Select(l => l.Area).Append(layout.Square).Concat(Membership.Lots(town)).ToList();
        if (layout.Civic is { } civic) keepOff.Add(civic);
        keepOff.AddRange(town.Built.Append(town.Site).Where(s => s != null).Select(s => s!.Area).Select(a => new Rect(a.X, a.Z, a.Width, a.Depth)));
        foreach (var job in WorkAreas.AllJobs)
            keepOff.AddRange(WorkAreas.Pair(town.Markers, job).areas.Select(a => new Rect(a.MinX, a.MinZ, a.Width, a.Depth)));
        keepOff.AddRange(town.PitStores.Concat(town.PitFields).Select(p => new Rect(p.MinX, p.MinZ, p.MaxX - p.MinX + 1, p.MaxZ - p.MinZ + 1)));

        foreach (var junction in WellPlan.Junctions(layout.RoadArms))
        {
            if (town.Wells().Any(w => System.Math.Max(System.Math.Abs(w.X - junction.x), System.Math.Abs(w.Z - junction.z)) < WellPlan.Apart)) continue;
            var middle = new BlockPos(junction.x, 1, junction.z);
            if (ba.GetChunkAtBlockPos(middle) == null) continue;
            middle.Y = ba.GetTerrainMapheightAt(middle);
            var road = ba.GetBlock(middle).Code?.Path ?? "";
            if (!road.StartsWith("packeddirt") && !road.StartsWith("stonepath")) continue;   // not paved yet
            foreach (var (x, z) in WellPlan.Beside(junction, layout.RoadArms, keepOff))
            {
                if (Level(api.World, x, z) is not { } y || System.Math.Abs(y - middle.Y) > 1) continue;
                Put(api, water, x, y, z);
                town.JunctionWells.Add(new BlockCoord(x, y, z));
                mod.Roads?.Invalidate(town);
                TownRegistry.Record(town, api.World.Calendar.TotalDays, "The town put a well by a road junction.");
                api.Logger.Notification("[VintageTowns] {0} put up a well by a road junction at {1}", town.Name, new BlockCoord(x, y, z));
                return;
            }
        }
    }

    /// <summary>The ground's height here when the well would stand on it: level, loaded, and nothing and nobody in the way.</summary>
    private static int? Level(IWorldAccessor world, int cx, int cz)
    {
        var ba = world.BlockAccessor;
        var p = new BlockPos(cx, 1, cz);
        if (ba.GetChunkAtBlockPos(p) == null) return null;
        int y = ba.GetRainMapHeightAt(p);
        bool Clear(Block b) => b.Id == 0 || b.Replaceable >= 6000 && !b.IsLiquid();
        while (y > 1 && Clear(ba.GetBlock(p.Set(cx, y, cz)))) y--;
        for (int dx = -WellPlan.Keep; dx <= WellPlan.Keep; dx++)
            for (int dz = -WellPlan.Keep; dz <= WellPlan.Keep; dz++)
            {
                p.Set(cx + dx, y, cz + dz);
                if (ba.GetChunkAtBlockPos(p) == null || !ba.GetBlock(p).SideSolid[BlockFacing.UP.Index]) return null;
                bool under = System.Math.Abs(dx) <= 1 && System.Math.Abs(dz) <= 1;
                for (int up = 1; up <= (under ? 5 : 2); up++)
                    if (!Clear(ba.GetBlock(p.Set(cx + dx, y + up, cz + dz)))) return null;
            }
        var middle = new Vec3d(cx + 0.5, y + 1, cz + 0.5);
        return world.GetEntitiesAround(middle, 2.5f, 3, e => e is EntityAgent { Alive: true }).Length == 0 ? y : null;
    }

    /// <summary>Where someone stands to draw water from the well; null when there is no well with water in it.</summary>
    public static BlockPos? Stand(IWorldAccessor world, VintageTownsModSystem? mod, TownData town)
    {
        if (town.Well is not { } w || mod?.Walkers is not { } walkers) return null;
        var ba = world.BlockAccessor;
        var at = new BlockPos(w.X, w.Y, w.Z);
        if (ba.GetChunkAtBlockPos(at) == null || ba.GetBlock(at, BlockLayersAccess.Fluid).Id == 0) return null;
        foreach (var side in new[] { BlockFacing.SOUTH, BlockFacing.NORTH, BlockFacing.EAST, BlockFacing.WEST })
        {
            var n = at.AddCopy(side.Normali.X * 2, 1, side.Normali.Z * 2);
            if (walkers.Standable(n.X, n.Y, n.Z)) return n;
        }
        return null;
    }
}
