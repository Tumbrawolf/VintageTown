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
        if (town.Well is { } had)
        {
            var at = new BlockPos(had.X, had.Y, had.Z);
            if (ba.GetChunkAtBlockPos(at) != null && ba.GetBlock(at).Id == 0 && ba.GetBlock(at, BlockLayersAccess.Fluid).Id == 0)
                ba.SetBlock(water.BlockId, at, BlockLayersAccess.Fluid);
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
            foreach (var (dx, dy, dz, code) in WellPlan.Blocks())
                if (api.World.GetBlock(new AssetLocation("game", code)) is { } block) ba.SetBlock(block.BlockId, new BlockPos(x + dx, y + dy, z + dz));
                else api.Logger.Warning("[VintageTowns] The well wants a block the game does not have: {0}", code);
            var middle = new BlockPos(x, y, z);
            for (int up = 0; up <= 3; up++) ba.SetBlock(0, middle.UpCopy(up));
            ba.SetBlock(water.BlockId, middle, BlockLayersAccess.Fluid);
            town.Well = new BlockCoord(x, y, z);
            mod.Roads?.Invalidate(town);
            TownRegistry.Record(town, api.World.Calendar.TotalDays, "The town put a well in the square.");
            api.Logger.Notification("[VintageTowns] {0} put up a well at {1}", town.Name, town.Well);
            return;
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
