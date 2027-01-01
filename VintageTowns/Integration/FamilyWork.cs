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
        if (!mod.Config.Families) return;
        int day = (int)api.World.Calendar.TotalDays;
        var rand = api.World.Rand;
        if (Couples.Pair(town, day, mod.Config.CoupleChancePerDay, rand.NextDouble, rand.Next) is not { } pair) return;
        string news = $"{pair.a.Name} and {pair.b.Name} became a couple, the {pair.a.Family} family.";
        TownRegistry.Record(town, api.World.Calendar.TotalDays, news, lasting: true);
        api.Logger.Notification("[VintageTowns] {0}: {1}", town.Name, news);
    }
}
