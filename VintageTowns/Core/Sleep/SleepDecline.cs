using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core.Sleep;

/// <summary>
/// How a hungry sleeping town loses its people (decisions 683, 685, 686): food goes first to those who mean to stay, each of the
/// others decides for themselves whether to leave, and those who stay can die of it.
/// </summary>
public static class SleepDecline
{
    public const int LeaveAfter = 2, DieAfter = 14;
    public const double LeaveChance = 0.2, DeathChance = 0.05;

    /// <summary>About one in four never leaves (decision 686): the same answer for a person every time.</summary>
    /// <summary>The server's setting for how many never leave.</summary>
    public static double StayShare = 0.25;

    public static bool Stays(NpcData n)
    {
        uint hash = 2166136261;
        foreach (char c in n.Id) hash = (hash ^ c) * 16777619;
        return (hash >> 7) % 100 < StayShare * 100;
    }

    private static bool BringsFood(string job) => job == Jobs.Farmer || job == Jobs.Gatherer || job == Jobs.Hunter || job == Jobs.Cook;

    /// <summary>Who gets to eat first: those who stay, then children, then those who bring food in, then the rest (decision 685).</summary>
    private static int Rank(NpcData n) => n.Child ? 1 : Stays(n) ? 0 : BringsFood(n.Job) ? 2 : 3;

    /// <summary>
    /// Shares out the food there was yesterday: <paramref name="hungry"/> is the share of the town's appetite that went unmet, and
    /// it falls on those at the back. Hunters feed themselves.
    /// </summary>
    public static void Feed(TownData town, double hungry)
    {
        var table = town.Npcs.Where(n => n.Job != Jobs.Hunter && !n.OnTrial).OrderBy(Rank).ThenBy(n => n.Id, StringComparer.Ordinal).ToList();
        double food = table.Sum(Births.Appetite) * (1 - hungry);
        foreach (var n in town.Npcs.Except(table)) n.DaysShort = 0;
        foreach (var n in table)
        {
            double wants = Births.Appetite(n);
            if (food >= wants - 1e-6) { food -= wants; n.DaysShort = 0; }
            else n.DaysShort++;
        }
    }

    /// <summary>Who leaves and who dies today. Both are taken off the town's list; the dead are given a grave.</summary>
    public static (List<NpcData> left, List<NpcData> died) Run(TownData town, int day, Random rng)
    {
        var left = new List<NpcData>();
        var died = new List<NpcData>();
        bool Here(string id) => town.Npcs.Any(p => p.Id == id);
        void Leave(NpcData n)
        {
            if (!town.Npcs.Remove(n)) return;
            left.Add(n);
            TownRegistry.Record(town, day, $"{n.Name} left for want of food.", lasting: true);
        }

        foreach (var n in town.Npcs.Where(n => !n.Child).ToList())
        {
            if (Stays(n))
            {
                if (n.DaysShort < DieAfter || rng.NextDouble() >= DeathChance) continue;
                if (!TownRegistry.RemoveDead(town, n, day, "hunger")) continue;
                died.Add(n);
            }
            else if (n.DaysShort >= LeaveAfter && rng.NextDouble() < LeaveChance) Leave(n);
        }
        // Children go when no parent of theirs is left to stay by
        foreach (var child in town.Npcs.Where(n => n.Child && !n.Parents.Any(Here)).ToList())
            if (child.DaysShort >= LeaveAfter || left.Any(p => child.Parents.Contains(p.Id))) Leave(child);

        if (left.Count + died.Count > 0) TownRegistry.AssignBeds(town);
        if (town.Npcs.Count == 0 && town.Fallen == 0)
        {
            town.Fallen = day;
            TownRegistry.Record(town, day, $"Nobody is left in {town.Name}.", lasting: true);
        }
        return (left, died);
    }

    /// <summary>
    /// A morning in a town somebody is watching (decision 725): the same rules, but only while the stores are truly short, so
    /// one person who could not get to their food does not count as famine.
    /// </summary>
    public static (List<NpcData> left, List<NpcData> died) Awake(TownData town, int day, Random rng, double foodDays)
    {
        if (foodDays >= 1) return (new(), new());
        foreach (var n in town.Npcs.Where(n => n.Job == Jobs.Hunter || n.OnTrial)) n.DaysShort = 0;
        return Run(town, day, rng);
    }

    /// <summary>Takes up to <paramref name="days"/> days of food for one person out of the stores (decision 688).</summary>
    public static void TakeFood(Ledger ledger, Func<string, double> foodDays, double days)
    {
        foreach (var code in ledger.Stock.Keys.Where(k => k != SleepDay.Meal && foodDays(k) > 0).OrderBy(k => k, StringComparer.Ordinal).ToList())
        {
            if (days <= 1e-9) return;
            double each = foodDays(code);
            int n = Math.Min(ledger.Stock[code], (int)Math.Ceiling(days / each - 1e-9));
            if (n <= 0) continue;
            ledger.Take(Crafting.Ingredient.Of(n, code));
            days -= n * each;
        }
    }
}
