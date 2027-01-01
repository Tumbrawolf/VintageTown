using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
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

    private int WalkTo => mod.Config.LeaverWalk;

    private System.Func<int, Ledger, SleepTown, bool>? People(TownData town, SleepState sleep)
    {
        if (mod.Spawner is not { } spawner) return null;
        double year = Math.Max(1, api.World.Calendar.DaysPerYear), grow = GrowDaysOfChild;
        var rules = new PeopleRules(mod.Config.Families, mod.Config.CoupleChancePerDay, mod.Config.ChildChancePerDay, grow,
            mod.Config.NewcomersPerYear > 0 ? year / mod.Config.NewcomersPerYear : 0, mod.Config.MaxTownPopulation);
        return (day, ledger, asleep) =>
        {
            double food = ledger.Stock.Sum(e => Math.Max(0, e.Value) * sleep.FoodDays.GetValueOrDefault(e.Key)) / Math.Max(1, town.Mouths);
            var rng = new Random(sleep.Seed ^ (day * 7919));
            var news = SleepPeople.Day(town, day, food, sleep.Hungry, rules, rng, () =>
            {
                string gender = spawner.RandomGender();
                var npc = mod.Towns.AddNpc(town, spawner.RandomName(town, gender), gender, api.World.Calendar.TotalHours);
                sleep.Joined.Add(npc.Id);
                return npc;
            });
            spawner.NameFamilies(town);
            foreach (var line in news) api.Logger.Notification("[VintageTowns] {0} (asleep): {1}", town.Name, line);
            var (left, died) = SleepDecline.Run(town, day, rng);
            foreach (var dead in died) api.Logger.Notification("[VintageTowns] {0} (asleep): {1} died of hunger", town.Name, Couples.FullName(dead));
            foreach (var gone in left) Depart(town, sleep, gone, ledger, day);
            CountHands(town, sleep);
            asleep.Farmers = sleep.Farmers; asleep.Woodcutters = sleep.Woodcutters; asleep.Builders = sleep.Builders; asleep.Diggers = sleep.Diggers;
            asleep.Miners = sleep.Miners; asleep.Hunters = sleep.Hunters; asleep.Helpers = sleep.Helpers; asleep.Potters = sleep.Potters;
            asleep.Smiths = sleep.Smiths; asleep.Tailors = sleep.Tailors;
            sleep.Mouths = asleep.Mouths = town.Mouths;
            asleep.Young = town.Npcs.Count(n => n.Child && !Births.OfAge(n, day, grow));
            // Those grown or come in since the town fell asleep have no job yet, and gather
            asleep.Gatherers = sleep.Gatherers + town.Npcs.Count(n => n.Child ? Births.OfAge(n, day, grow) : n.Job == Jobs.None && sleep.Joined.Contains(n.Id));
            return town.Npcs.Count > 0;
        };
    }

    /// <summary>
    /// Someone leaving takes a few days' food and what is in their bed chest (decision 688), and goes to the nearest town with a
    /// bed and food for them; with none near enough they are out in the camps (decision 687).
    /// </summary>
    private void Depart(TownData town, SleepState sleep, NpcData npc, Ledger ledger, int day)
    {
        sleep.Joined.Remove(npc.Id);
        // A guest who has had enough goes back to the camp they came from
        if (npc.Guest != "" && mod.Towns.Towns.FirstOrDefault(t => t.Id == npc.Guest) is { Outcasts: not null } home)
        {
            CampLife.Return(town, home, npc);
            api.Logger.Notification("[VintageTowns] {0} (asleep): {1} went back to the camp", town.Name, Couples.FullName(npc));
            return;
        }
        double Held() => ledger.Stock.Sum(s => s.Value * sleep.FoodDays.GetValueOrDefault(s.Key));
        double before = Held();
        SleepDecline.TakeFood(ledger, code => sleep.FoodDays.GetValueOrDefault(code), 3);
        double carried = before - Held();
        if (npc.HasOwnChest) sleep.LeftChests.Add(npc.OwnChest);
        npc.HasOwnChest = npc.HasBed = npc.HasHome = false;

        long Away(TownData t) => (long)(t.Center.X - town.Center.X) * (t.Center.X - town.Center.X) + (long)(t.Center.Z - town.Center.Z) * (t.Center.Z - town.Center.Z);
        var to = mod.Towns.Towns.Where(t => t != town && t.Fallen == 0 && t.Npcs.Count > 0 && Away(t) <= (long)WalkTo * WalkTo && t.FoodDaysNow >= Births.FoodDaysWanted
                && t.Beds.Any(b => !Households.Reserved(t, b) && !t.Npcs.Any(n => n.HasBed && n.Bed.Equals(b))))
            .OrderBy(Away).FirstOrDefault();
        if (to == null)
        {
            Leavers.Join(town, npc, foodDays: carried);
            api.Logger.Notification("[VintageTowns] {0} (asleep): {1} left, with nowhere near to go", town.Name, Couples.FullName(npc));
            return;
        }
        npc.PartnerId = to.Npcs.Any(n => n.Id == npc.PartnerId) ? npc.PartnerId : "";
        npc.Job = Jobs.None;
        npc.DaysShort = 0;
        to.Npcs.Add(npc);
        TownRegistry.AssignBeds(to);
        TownRegistry.Record(to, api.World.Calendar.TotalDays, $"{npc.Name} came from {town.Name} and stayed.", lasting: true);
        api.Logger.Notification("[VintageTowns] {0} (asleep): {1} left for {2}", town.Name, Couples.FullName(npc), to.Name);
        if (to.Sleep is { } there) there.Joined.Add(npc.Id);
        else GiveBody(to, npc);
    }

    /// <summary>What those who left took from their bed chests.</summary>
    private void Departures(TownData town, SleepState sleep)
    {
        foreach (var at in sleep.LeftChests)
        {
            if (TownStorage.Inventory(api.World, at) is not { } inventory) continue;
            foreach (var slot in inventory.Where(s => !s.Empty)) { slot.Itemstack = null; slot.MarkDirty(); }
        }
        sleep.LeftChests.Clear();
    }

    /// <summary>A body still standing for someone who has left or died while the town slept is taken away.</summary>
    private void Strays()
    {
        var known = mod.Towns.Towns.ToDictionary(t => t.Id, t => t.Npcs.Select(n => n.Id).ToHashSet());
        foreach (var person in api.World.LoadedEntities.Values.OfType<Entities.EntityTownsperson>()
            .Where(e => known.TryGetValue(e.TownId, out var ids) && !ids.Contains(e.NpcId)).ToList())
            api.World.DespawnEntity(person, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
    }

    private bool GiveBody(TownData town, NpcData npc)
    {
        if (mod.Spawner is not { } spawner) return false;
        var ground = new BlockPos(town.Center.X, town.Center.Y, town.Center.Z);
        var at = npc.HasBed ? new Vec3d(npc.Bed.X + 0.5, npc.Bed.Y + 1, npc.Bed.Z + 0.5)
            : new Vec3d(ground.X + 0.5, api.World.BlockAccessor.GetTerrainMapheightAt(ground) + 1, ground.Z + 0.5);
        return spawner.Spawn(town, npc, at) != null;
    }

    /// <summary>Gives a body to everyone who was born or came in while the town slept.</summary>
    private void Arrivals(TownData town, SleepState sleep)
    {
        if (sleep.Joined.Count == 0) return;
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
            if (GiveBody(town, npc)) came++;
        }
        sleep.Joined.Clear();
        TownRegistry.AssignBeds(town);
        api.Logger.Notification("[VintageTowns] {0}: {1} new townspeople are there on waking", town.Name, came);
    }
}
