using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>Families (decision 640): family names for everyone, and couples pairing up as the days go by.</summary>
public static class FamilyWork
{
    public static void Run(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        mod.Spawner?.NameFamilies(town);
        MoveIn(api, town);
        if (!mod.Config.Families) return;
        int day = (int)api.World.Calendar.TotalDays;
        var rand = api.World.Rand;
        GrowUp(api, mod, town, day);
        Birth(api, mod, town, day);
        if (Couples.Pair(town, day, mod.Config.CoupleChancePerDay, rand.NextDouble, rand.Next) is not { } pair) return;
        string news = $"{pair.a.Name} and {pair.b.Name} became a couple, the {pair.a.Family} family.";
        TownRegistry.Record(town, api.World.Calendar.TotalDays, news, lasting: true);
        api.Logger.Notification("[VintageTowns] {0}: {1}", town.Name, news);
        MoveIn(api, town);
    }

    /// <summary>
    /// A child of age becomes an adult (decision 643): the child's body is swapped for an adult one with the same name, family and
    /// everything else. Waits while the child isn't loaded or is hurt.
    /// </summary>
    private static void GrowUp(ICoreServerAPI api, VintageTownsModSystem mod, TownData town, int day)
    {
        if (mod.Spawner is not { } spawner) return;
        double grow = mod.Config.ChildGrowsUpInYears * api.World.Calendar.DaysPerYear;
        foreach (var npc in town.Npcs.Where(n => Births.OfAge(n, day, grow)).ToList())
        {
            if (api.World.GetEntityById(npc.EntityId) is not Entities.EntityTownsperson { Alive: true } small || Wounds.IsDown(npc)) continue;
            var pos = small.Pos.XYZ;
            npc.Child = false;
            npc.Job = Jobs.None;
            mod.Reservations.ReleaseAll(npc.Id);
            var goods = small.Carry?.Where(s => !s.Empty).Select(s => s.Itemstack!).ToList() ?? new();
            mod.Piles?.Unclaim(npc.Id);
            api.World.DespawnEntity(small, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
            // What they were carrying goes with them
            if (spawner.Spawn(town, npc, pos) is Entities.EntityTownsperson { Carry: { } bag } grown)
            {
                for (int i = 0; i < goods.Count && i < bag.Count; i++) bag[i].Itemstack = goods[i];
                grown.SaveCarry();
            }
            string news = $"{npc.Name} {npc.Family} is grown.";
            TownRegistry.Record(town, api.World.Calendar.TotalDays, news, lasting: true);
            api.Logger.Notification("[VintageTowns] {0}: {1}", town.Name, news);
            MoveIn(api, town);
        }
    }

    private static void Birth(ICoreServerAPI api, VintageTownsModSystem mod, TownData town, int day)
    {
        if (mod.Spawner is not { } spawner || town.BirthDayPlusOne == day + 1) return;
        if (mod.Config.MaxTownPopulation > 0 && town.Npcs.Count >= mod.Config.MaxTownPopulation) return;
        if (mod.Books?.Read(town) is not { } ledger) return;   // stores can't be read just now: look again shortly
        double food = ledger.FoodDays(town.Npcs.Count, mod.Config.SatietyPerDay);
        double grow = mod.Config.ChildGrowsUpInYears * api.World.Calendar.DaysPerYear;
        if (Births.Due(town, day, mod.Config.ChildChancePerDay, grow, food, api.World.Rand.NextDouble, api.World.Rand.Next) is not { } couple) return;

        // Beside a parent, or by the family's bed if neither is about
        var by = api.World.GetEntityById(couple.a.EntityId) ?? api.World.GetEntityById(couple.b.EntityId);
        if (by == null && !couple.a.HasBed) return;
        var pos = by?.Pos.XYZ ?? new Vintagestory.API.MathTools.Vec3d(couple.a.Bed.X + 0.5, couple.a.Bed.Y + 1, couple.a.Bed.Z + 0.5);
        var child = spawner.CreateChild(town, couple.a, couple.b, pos);
        string news = $"{couple.a.Name} and {couple.b.Name} {(couple.a.Gender != couple.b.Gender ? "had" : "took in")} a child, {child.Name} {child.Family}.";
        TownRegistry.Record(town, api.World.Calendar.TotalDays, news, lasting: true);
        api.Logger.Notification("[VintageTowns] {0}: {1}", town.Name, news);
    }

    /// <summary>Hands out houses and beds, and notes a family getting a house.</summary>
    private static void MoveIn(ICoreServerAPI api, TownData town)
    {
        var without = town.Npcs.Where(n => !n.HasHome).Select(n => n.Id).ToHashSet();
        TownRegistry.AssignBeds(town);
        foreach (var family in town.Npcs.Where(n => n.HasHome && without.Contains(n.Id)).GroupBy(n => n.Home).ToList())
        {
            string news = $"The {family.First().Family} family has a house of their own.";
            TownRegistry.Record(town, api.World.Calendar.TotalDays, news);
            var home = family.Key;
            bool standing = town.Standing().Any(b => b.Area.X == home.X && b.Area.Z == home.Z);
            api.Logger.Notification("[VintageTowns] {0}: {1} The hut at {2}, {3} is {4}; {5} of {6} have a bed in it.", town.Name, news, home.X, home.Z,
                standing ? "standing" : "being built", family.Count(n => n.HasBed && Households.OwnBed(town, n, n.Bed)), family.Count());
        }
    }
}
