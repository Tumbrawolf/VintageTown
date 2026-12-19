using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core.Planning;

/// <summary>What a town has in its stores right now (docs/PLANNER.md section 1).</summary>
public class Ledger
{
    public const string Food = "food";

    /// <summary>Amount by category code from config/goods.json, plus tools as "tool:axe" and so on.</summary>
    public Dictionary<string, double> Goods { get; } = new();

    /// <summary>Food by kind (fruit, vegetable, ...), in satiety.</summary>
    public Dictionary<string, double> FoodKinds { get; } = new();

    public int Slots { get; set; }
    public int FreeSlots { get; set; }

    public double TotalFood => FoodKinds.Values.Sum();
    public double this[string code] => Goods.TryGetValue(code, out double n) ? n : 0;
    public void Add(string code, double n) => Goods[code] = this[code] + n;
    public void AddFood(string kind, double satiety) => FoodKinds[kind] = (FoodKinds.TryGetValue(kind, out double n) ? n : 0) + satiety;

    public double FoodDays(int people, double satietyPerDay) => TotalFood / Math.Max(1, people * satietyPerDay);
}

/// <summary>Daily snapshots of the stores, to see what's growing and what's running down.</summary>
public static class LedgerHistory
{
    public const int DaysKept = 8;

    /// <summary>Saves today's amounts once a day. Returns false if today is already saved.</summary>
    public static bool Snapshot(TownData town, Ledger ledger, int day)
    {
        if (town.LedgerDays.Count > 0 && town.LedgerDays[^1].Day >= day) return false;
        var amounts = new Dictionary<string, double>(ledger.Goods) { [Ledger.Food] = ledger.TotalFood };
        town.LedgerDays.Add(new LedgerDay { Day = day, Amounts = amounts });
        while (town.LedgerDays.Count > DaysKept) town.LedgerDays.RemoveAt(0);
        return true;
    }

    /// <summary>
    /// Average change per day since the oldest snapshot, or null with less than a day to compare. Counts
    /// everything, including what players add or take.
    /// </summary>
    public static double? ChangePerDay(TownData town, string code, double now, double today)
    {
        var first = town.LedgerDays.FirstOrDefault();
        if (first == null || today - first.Day < 1) return null;
        return (now - (first.Amounts.TryGetValue(code, out double then) ? then : 0)) / (today - first.Day);
    }
}
