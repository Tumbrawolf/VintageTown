using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// Children (decision 642, docs/FAMILIES.md step 3). A couple with a house of their own has one now and then, while the town is
/// fed and there is a bed at home for it. Pure rules.
/// </summary>
public static class Births
{
    /// <summary>Days of food a town wants stored before anyone has a child.</summary>
    public const double FoodDaysWanted = 5;

    /// <summary>A child eats this share of what an adult does.</summary>
    public const double FoodShare = 0.5;

    public static double Appetite(NpcData n) => (n.Child ? FoodShare : 1) * (n.Guest == "" ? 1 : CampLife.Ration);

    public static IEnumerable<NpcData> ChildrenOf(TownData town, NpcData a) => town.Npcs.Where(c => c.Parents.Contains(a.Id));

    /// <summary>
    /// Whether this couple could have a child today: their own hut is up with a bed free for one, and any child they already have
    /// is past the small stage (half way to grown).
    /// </summary>
    public static bool Could(TownData town, NpcData a, NpcData b, int day, double growDays)
    {
        if (!a.HasHome || !b.HasHome || !a.Home.Equals(b.Home)) return false;
        if (town.Standing().FirstOrDefault(s => s.Building == Design.Hut.Key && s.Area.X == a.Home.X && s.Area.Z == a.Home.Z) is not { } hut)
            return false;
        var r = hut.Area;
        int beds = town.Beds.Count(bed => bed.X >= r.X && bed.X < r.X + r.Width && bed.Z >= r.Z && bed.Z < r.Z + r.Depth);
        if (beds <= town.Npcs.Count(n => n.HasHome && n.Home.Equals(a.Home))) return false;
        return !ChildrenOf(town, a).Concat(ChildrenOf(town, b)).Any(c => c.Child && day - c.BornDay < growDays / 2);
    }

    /// <summary>
    /// Once a day: with the given chance, one of the couples who could have a child has one. Nobody does while someone is going
    /// short of food or the stores are low. Returns the parents, or null.
    /// </summary>
    public static (NpcData a, NpcData b)? Due(TownData town, int day, double chance, double growDays, double foodDays, Func<double> roll,
        Func<int, int> pick)
    {
        if (town.BirthDayPlusOne == day + 1) return null;
        town.BirthDayPlusOne = day + 1;
        if (foodDays < FoodDaysWanted || town.Npcs.Any(n => !n.OnTrial && n.DaysShort > 0)) return null;
        var couples = (from a in town.Npcs
                       let b = Couples.PartnerOf(town, a)
                       where b != null && string.CompareOrdinal(a.Id, b.Id) < 0 && Could(town, a, b, day, growDays)
                       select (a, b: b!)).ToList();
        if (couples.Count == 0 || roll() >= chance) return null;
        return couples[pick(couples.Count)];
    }

    /// <summary>Whether a child has reached grown-up age (decision 643), counted from the day it was born.</summary>
    public static bool OfAge(NpcData n, int day, double growDays) => n.Child && day - n.BornDay >= growDays;

    /// <summary>Makes a newly added person this couple's child.</summary>
    public static void Adopt(NpcData child, NpcData a, NpcData b, int day)
    {
        child.Child = true;
        child.BornDay = day;
        child.Parents = new List<string> { a.Id, b.Id };
        child.Family = a.Family;
        child.Home = a.Home;
        child.HasHome = true;
    }
}
