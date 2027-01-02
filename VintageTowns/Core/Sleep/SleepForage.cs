using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using VintageTowns.Core.Crafting;

namespace VintageTowns.Core.Sleep;

/// <summary>Something growing or lying where a town's gatherers can get at it, noted as the town fell asleep.</summary>
[ProtoContract]
public sealed class SleepSpot
{
    [ProtoMember(1)] public int X;
    [ProtoMember(2)] public int Y;
    [ProtoMember(3)] public int Z;
    [ProtoMember(4)] public string Kind = "";
    [ProtoMember(5)] public string Item = "";
    [ProtoMember(6)] public int Amount;
    /// <summary>Days until it bears again; 0 for what is gone once taken.</summary>
    [ProtoMember(7)] public int Regrow;
    [ProtoMember(8)] public int DaysLeft;
    [ProtoMember(9)] public bool Picked;
    /// <summary>A second thing it gives, as a wild crop gives seed.</summary>
    [ProtoMember(10)] public string Also = "";
    [ProtoMember(11)] public int AlsoAmount;

    public bool Ready => DaysLeft <= 0 && !(Picked && Regrow == 0);
}

/// <summary>
/// A sleeping town's gathering and hunting (decision 665), by the same rules as awake: a spot at a time for the gatherers, food
/// before sticks and stones; for a hunter the day's chance on the hunting ground, and each baited trap's chance of a catch.
/// </summary>
public static class SleepForage
{
    /// <summary>
    /// What one pair of hands gets to in a day. Set against an awake town run from the same save: at 10 the sleeping town ended
    /// 11 days with two thirds more food than the awake one.
    /// </summary>
    public const int PicksAGathererADay = 7;
    /// <summary>With less food than this in store others leave their work to gather.</summary>
    public const double UrgentDays = 3;
    public const int StonesWanted = 32, RoastsAHunterADay = 10;

    public static double FoodInStore(Ledger ledger, SleepTown town) =>
        ledger.Stock.Where(e => e.Value > 0).Sum(e => e.Value * town.FoodDays(e.Key)) / Math.Max(1, town.Eaters);

    /// <summary>Returns the spots gathered from.</summary>
    public static int Gather(Ledger ledger, SleepTown town, int day)
    {
        foreach (var spot in town.Spots)
            if (spot.DaysLeft > 0) spot.DaysLeft--;

        double food = FoodInStore(ledger, town);
        // Woodcutters with nothing left to fell gather, as they do awake
        int hands = town.Gatherers + (town.Woodland.Standing.Values.Sum() == 0 ? town.Woodcutters : 0) + (food < UrgentDays ? town.Helpers : 0);
        int left = hands * PicksAGathererADay, picked = 0;
        var held = ledger.Stock.ToDictionary(s => s.Key.Substring(s.Key.IndexOf(':') + 1), s => s.Value);
        bool winter = town.Winter(day);
        // Grass and tule for the roof and beds being built: one pair of hands, before anything else unless food is short; it takes a blade
        bool blade = ledger.Has("game:knife-*") || ledger.Has("game:scythe-*");
        int grass = blade ? SleepBuilding.GrassFor(ledger, town) : 0, thatch = blade ? SleepBuilding.ThatchFor(ledger, town) : 0, cut = 0;
        bool grassFirst = food >= UrgentDays;
        foreach (var spot in town.Spots.OrderBy(s => s.Kind is "grass" or "tule" && grassFirst ? 0 : town.FoodDays(s.Item) > 0 ? 1 : 2))
        {
            if (left <= 0) break;
            if (!spot.Ready || winter && spot.Kind != "loose") continue;
            bool roofing = spot.Kind is "grass" or "tule";
            if (roofing)
            {
                if (cut >= PicksAGathererADay || ledger.Stock.GetValueOrDefault(spot.Item) >= (spot.Kind == "tule" ? thatch : grass)) continue;
                cut++;
            }
            else if (town.FoodDays(spot.Item) > 0)
            {
                if (food >= Hunting.PlentyDays) continue;
                food += spot.Amount * town.FoodDays(spot.Item) / Math.Max(1, town.Eaters);
            }
            else if (ledger.Stock.GetValueOrDefault(spot.Item) >= Wanted(spot.Item)) continue;
            // Grass for a roof is cut past the usual store of it, as awake: what the roof wants is its own limit
            if (!roofing && !town.Storehouse && Stockpile.Full(held, spot.Item.Substring(spot.Item.IndexOf(':') + 1))) continue;
            ledger.Add(spot.Item, spot.Amount);
            if (spot.Also != "") ledger.Add(spot.Also, spot.AlsoAmount);
            spot.Picked = true;
            spot.DaysLeft = spot.Regrow;
            picked++;
            left--;
        }
        return picked;
    }

    private static int Wanted(string item) => item == "game:stick" ? Bootstrap.SticksWanted : item.StartsWith("game:flint") ? Bootstrap.FlintWanted : StonesWanted;

    /// <summary>Returns the raw meat brought in.</summary>
    public static int Hunt(Ledger ledger, SleepTown town, int day)
    {
        if (town.Hunters == 0 || FoodInStore(ledger, town) >= Hunting.PlentyDays) return 0;
        int meat = 0;
        var luck = new Random(unchecked(town.Seed * 397 ^ day * 7919));
        bool armed = ledger.Has("game:spear-*") || ledger.Has("game:bow-*");
        for (int i = 0; i < town.Hunters && armed; i++)
        {
            if (luck.NextDouble() >= Hunting.EmptyGroundChance) continue;
            int pieces = Math.Min(Hunting.EmptyGroundMost, Hunting.EmptyGroundLeast + luck.Next(Hunting.EmptyGroundMost - Hunting.EmptyGroundLeast + 1));
            ledger.Add("game:redmeat-raw", pieces);
            ledger.Add("game:fat", Hunting.FatWith(pieces));
            meat += pieces;
        }
        for (int trap = 0; trap < town.Traps; trap++)
        {
            if (luck.NextDouble() >= Hunting.TrapCatchChance) continue;
            if (town.Bait.FirstOrDefault(b => ledger.Stock.GetValueOrDefault(b) > 0) is not { } bait) break;
            ledger.Take(Ingredient.Of(1, bait));
            foreach (var got in town.TrapCatch)
            {
                ledger.Add(got.Key, got.Value);
                if (got.Key.EndsWith("meat-raw")) meat += got.Value;
            }
        }
        return meat;
    }

    /// <summary>Meat the pot did not take is cooked over the fire, as the hunter does, since it will not keep.</summary>
    public static void Roast(Ledger ledger, SleepTown town)
    {
        int left = town.Hunters * RoastsAHunterADay;
        foreach (var id in new[] { "cook-redmeat", "cook-poultry", "cook-bushmeat" })
            while (left > 0 && Recipes.Find(id) is { } recipe && SleepDay.Make(ledger, recipe)) left--;
    }
}
