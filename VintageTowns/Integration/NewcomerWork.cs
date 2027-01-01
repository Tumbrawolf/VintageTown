using System.Linq;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>Brings newcomers in at the end of one of the town's roads, by day (decision 504).</summary>
public static class NewcomerWork
{
    public static void Run(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        if (town.Fallen != 0) return;   // a fallen town is resettled, not joined
        var calendar = api.World.Calendar;
        if (mod.Spawner is not { } spawner || mod.Config.NewcomersPerYear <= 0 || calendar.HourOfDay is < 7 or > 17) return;
        if (mod.Config.MaxTownPopulation > 0 && town.Npcs.Count >= mod.Config.MaxTownPopulation) return;
        // Where they come in: the far end of a road, else the town's middle; nobody arrives onto land that isn't loaded
        var (x, z) = (town.Center.X, town.Center.Z);
        if (town.Layout is { Valid: true } data && TownLayout.FromData(data).RoadArms is { Count: > 0 } arms)
        {
            var arm = arms.ElementAt(api.World.Rand.Next(arms.Count));
            bool wide = arm.Width >= arm.Depth;
            x = wide ? (System.Math.Abs(arm.X - town.Center.X) > System.Math.Abs(arm.MaxX - town.Center.X) ? arm.X : arm.MaxX) : arm.MidX;
            z = wide ? arm.MidZ : (System.Math.Abs(arm.Z - town.Center.Z) > System.Math.Abs(arm.MaxZ - town.Center.Z) ? arm.Z : arm.MaxZ);
        }
        var ground = new BlockPos(x, town.Center.Y, z);
        if (api.World.BlockAccessor.GetChunkAtBlockPos(ground) == null) return;

        double gap = calendar.DaysPerYear / mod.Config.NewcomersPerYear;
        if (!Newcomers.Arrive(town, calendar.TotalDays, gap, api.World.Rand.NextDouble())) return;

        int y = api.World.BlockAccessor.GetTerrainMapheightAt(ground) + 1;
        var (npc, entity) = spawner.CreateAndSpawn(town, new Vec3d(x + 0.5, y, z + 0.5));
        if (entity == null) return;
        TownRegistry.Record(town, calendar.TotalDays, $"{npc.Name} came to {town.Name} and stayed.", lasting: true);
        api.Logger.Notification("[VintageTowns] {0}: {1} arrived at {2}", town.Name, npc.Name, new BlockCoord(x, y, z));
    }
}
