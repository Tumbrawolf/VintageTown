using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>Gives a newly made town the years behind it: its people, graves and books now, its buildings as it is built up.</summary>
public static class PastWork
{
    private const int MostPeople = 12;

    public static void Give(ICoreServerAPI api, VintageTownsModSystem mod, TownData town, double fromSpawn, bool ruin)
    {
        if (mod.Spawner is not { } spawner) return;
        var calendar = api.World.Calendar;
        var random = new Random(api.World.Rand.Next());
        int years = Past.Years(fromSpawn, mod.Config.BuiltTownDistance, random);
        int most = mod.Config.MaxTownPopulation > 0 ? Math.Min(MostPeople, mod.Config.MaxTownPopulation) : MostPeople;
        NpcData Person()
        {
            var gender = spawner.RandomGender();
            var npc = mod.Towns.AddNpc(town, spawner.RandomName(town, gender), gender, calendar.TotalHours);
            spawner.NameFamilies(town);
            return npc;
        }
        int fell = Past.Run(town, (int)calendar.TotalDays, calendar.DaysPerYear, years, ruin, most, random, Person);
        town.PastYears = years;
        town.PastFall = fell;
        town.BuildUp = years <= 2 ? WorldTownPlan.Partly : WorldTownPlan.Full;

        // Those who came during the years get bodies; those who died in them are cleared away with the strays
        var present = api.World.LoadedEntities.Values.OfType<EntityTownsperson>().Where(e => e.TownId == town.Id).Select(e => e.NpcId).ToHashSet();
        var ground = new BlockPos(town.Center.X, town.Center.Y, town.Center.Z);
        int y = api.World.BlockAccessor.GetTerrainMapheightAt(ground) + 1;
        foreach (var npc in town.Npcs.Where(n => !present.Contains(n.Id)).ToList())
            spawner.Spawn(town, npc, new Vec3d(ground.X + 0.5 + random.Next(-2, 3), y, ground.Z + 0.5 + random.Next(-2, 3)));
        api.Logger.Notification("[VintageTowns] {0} has {1} year(s) behind it: {2} people, {3} grave(s), {4} book(s){5}", town.Name, years, town.Npcs.Count,
            town.Graves.Count, town.Books.Count, ruin ? ", and it did not last" : "");
    }

    /// <summary>Once a town that did not last has been built, it is left empty, as long ago as its past says.</summary>
    public static void Fall(ICoreServerAPI api, TownData town)
    {
        LibraryWork.Shelf(api, town);
        Past.Fall(town, town.PastFall, api.World.Rand);
        town.PastFall = 0;
        api.Logger.Notification("[VintageTowns] {0} stands empty", town.Name);
    }
}
