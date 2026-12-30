using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Vintagestory.API.Common;

namespace VintageTowns.Integration;

/// <summary>
/// Where food comes from and where it goes, for reading a long test (decision 563): satiety by source, and the items behind it.
/// The test's snapshot takes what has gathered up since the last one and writes it to the log; a player's game only keeps the totals.
/// </summary>
public static class Tally
{
    private static readonly SortedDictionary<string, double> food = new();
    private static readonly SortedDictionary<string, int> items = new();

    public static void Add(string source, double satiety)
    {
        if (satiety > 0) food[source] = food.GetValueOrDefault(source) + satiety;
    }

    /// <summary>Food put into storage, by name too, so an odd figure can be traced to what made it.</summary>
    /// <returns>True once, when so much of one thing has been put away since the last look that something is surely moving it in circles.</returns>
    public static bool Stored(string code, double each, int moved)
    {
        if (each <= 0 || moved <= 0) return false;
        int was = items.GetValueOrDefault("stored." + code);
        items["stored." + code] = was + moved;
        Add("stored", each * moved);
        return was <= Churn && was + moved > Churn;
    }

    private const int Churn = 500;

    private static Dictionary<string, (int count, double satiety)> Food(IWorldAccessor world, IInventory inventory) =>
        inventory.Where(s => !s.Empty && TownFood.Satiety(world, s.Itemstack, null) > 0)
            .GroupBy(s => s.Itemstack!.Collectible.Code.Path)
            .ToDictionary(g => g.Key, g => (g.Sum(s => s.StackSize), g.Sum(s => TownFood.Satiety(world, s.Itemstack, null) * s.StackSize)));

    /// <summary>Does something that puts things in a bag, and counts what food it brought as coming from this source.</summary>
    public static void Gained(IWorldAccessor world, string source, IInventory bag, Action take)
    {
        var before = Food(world, bag);
        take();
        foreach (var (code, now) in Food(world, bag))
        {
            var was = before.GetValueOrDefault(code);
            if (now.count <= was.count) continue;
            items[source + "." + code] = items.GetValueOrDefault(source + "." + code) + now.count - was.count;
            Add(source, now.satiety - was.satiety);
        }
    }

    /// <summary>What has gathered up since this was last asked, in days of food for one person; empty when nothing has.</summary>
    public static string Take(double satietyPerDay)
    {
        string text = string.Join(", ", food.Select(f => f.Key + "=" + (f.Value / satietyPerDay).ToString("0.00", CultureInfo.InvariantCulture))
            .Concat(items.Select(i => i.Key + "=" + i.Value)));
        food.Clear();
        items.Clear();
        return text;
    }
}
