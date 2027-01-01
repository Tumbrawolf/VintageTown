using System.Linq;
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
        if (Couples.Pair(town, day, mod.Config.CoupleChancePerDay, rand.NextDouble, rand.Next) is not { } pair) return;
        string news = $"{pair.a.Name} and {pair.b.Name} became a couple, the {pair.a.Family} family.";
        TownRegistry.Record(town, api.World.Calendar.TotalDays, news, lasting: true);
        api.Logger.Notification("[VintageTowns] {0}: {1}", town.Name, news);
        MoveIn(api, town);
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
            bool standing = town.Built.Any(b => b.Area.X == home.X && b.Area.Z == home.Z);
            api.Logger.Notification("[VintageTowns] {0}: {1} The hut at {2}, {3} is {4}; {5} of {6} have a bed in it.", town.Name, news, home.X, home.Z,
                standing ? "standing" : "being built", family.Count(n => n.HasBed && Households.OwnBed(town, n, n.Bed)), family.Count());
        }
    }
}
