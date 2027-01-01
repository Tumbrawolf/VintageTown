using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Sleep;

namespace VintageTowns.Integration;

/// <summary>
/// A sleeping town's people (decision 673). Whoever is born or arrives is written into the town at once and given a body when it
/// wakes; until then the new grown ones help with the gathering, and the children eat half a share.
/// </summary>
public sealed partial class SleepWork
{
    private double GrowDaysOfChild => mod.Config.ChildGrowsUpInYears * api.World.Calendar.DaysPerYear;

    private Action<int, Ledger, SleepTown>? People(TownData town, SleepState sleep)
    {
        if (mod.Spawner is not { } spawner) return null;
        double year = Math.Max(1, api.World.Calendar.DaysPerYear), grow = GrowDaysOfChild;
        var rules = new PeopleRules(mod.Config.Families, mod.Config.CoupleChancePerDay, mod.Config.ChildChancePerDay, grow,
            mod.Config.NewcomersPerYear > 0 ? year / mod.Config.NewcomersPerYear : 0, mod.Config.MaxTownPopulation);
        return (day, ledger, asleep) =>
        {
            double food = ledger.Stock.Sum(e => Math.Max(0, e.Value) * sleep.FoodDays.GetValueOrDefault(e.Key)) / Math.Max(1, town.Mouths);
            var news = SleepPeople.Day(town, day, food, sleep.Hungry, rules, new Random(sleep.Seed ^ (day * 7919)), () =>
            {
                string gender = spawner.RandomGender();
                var npc = mod.Towns.AddNpc(town, spawner.RandomName(town, gender), gender, api.World.Calendar.TotalHours);
                sleep.Joined.Add(npc.Id);
                return npc;
            });
            spawner.NameFamilies(town);
            foreach (var line in news) api.Logger.Notification("[VintageTowns] {0} (asleep): {1}", town.Name, line);
            sleep.Mouths = asleep.Mouths = town.Mouths;
            asleep.Young = town.Npcs.Count(n => n.Child && !Births.OfAge(n, day, grow));
            asleep.Gatherers = sleep.Gatherers + town.Npcs.Count(n => n.Child ? Births.OfAge(n, day, grow) : sleep.Joined.Contains(n.Id));
        };
    }

    /// <summary>Gives a body to everyone who was born or came in while the town slept.</summary>
    private void Arrivals(TownData town, SleepState sleep)
    {
        if (mod.Spawner is not { } spawner || sleep.Joined.Count == 0) return;
        int day = (int)api.World.Calendar.TotalDays;
        int came = 0;
        foreach (var npc in town.Npcs.Where(n => sleep.Joined.Contains(n.Id)).ToList())
        {
            if (Births.OfAge(npc, day, GrowDaysOfChild))
            {
                npc.Child = false;
                npc.Job = Jobs.None;
                TownRegistry.Record(town, api.World.Calendar.TotalDays, $"{npc.Name} {npc.Family} is grown.", lasting: true);
            }
            var ground = new BlockPos(town.Center.X, town.Center.Y, town.Center.Z);
            var at = npc.HasBed ? new Vec3d(npc.Bed.X + 0.5, npc.Bed.Y + 1, npc.Bed.Z + 0.5)
                : new Vec3d(ground.X + 0.5, api.World.BlockAccessor.GetTerrainMapheightAt(ground) + 1, ground.Z + 0.5);
            if (spawner.Spawn(town, npc, at) != null) came++;
        }
        sleep.Joined.Clear();
        TownRegistry.AssignBeds(town);
        api.Logger.Notification("[VintageTowns] {0}: {1} new townspeople are there on waking", town.Name, came);
    }
}
