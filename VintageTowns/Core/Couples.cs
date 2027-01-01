using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// Family names and couples (decision 640, docs/FAMILIES.md step 1). Everyone has a family name from the start; now and then two
/// single adults who are doing well pair up, and one takes the other's name. Pure rules.
/// </summary>
public static class Couples
{
    public static string FullName(NpcData n) => n.Family == "" ? n.Name : n.Name + " " + n.Family;

    public static NpcData? PartnerOf(TownData town, NpcData n) => n.PartnerId == "" ? null : town.Npcs.FirstOrDefault(o => o.Id == n.PartnerId);

    /// <summary>Gives a family name to anyone without one: one nobody in the town has, while there are any.</summary>
    public static void NameFamilies(TownData town, IReadOnlyList<string> pool, Func<int, int> pick)
    {
        if (pool.Count == 0) return;
        foreach (var npc in town.Npcs.Where(n => n.Family == ""))
        {
            var used = town.Npcs.Select(n => n.Family).ToHashSet();
            var free = pool.Where(f => !used.Contains(f)).ToList();
            var from = free.Count > 0 ? (IReadOnlyList<string>)free : pool;
            npc.Family = from[pick(from.Count)];
        }
    }

    /// <summary>Whether someone is single and settled enough to pair: grown, taken in for good, and not going short.</summary>
    public static bool Ready(NpcData n) => n.PartnerId == "" && n.Guest == "" && !n.Child && !n.OnTrial && n.DaysShort == 0;

    /// <summary>Parent and child, or two with a parent in common: never a couple.</summary>
    public static bool Related(NpcData a, NpcData b) =>
        a.Parents.Contains(b.Id) || b.Parents.Contains(a.Id) || a.Parents.Intersect(b.Parents).Any();

    /// <summary>
    /// Once a day: anyone whose partner is gone is single again, and with the given chance two of those ready become a couple.
    /// Returns the new couple, or null.
    /// </summary>
    public static (NpcData a, NpcData b)? Pair(TownData town, int day, double chance, Func<double> roll, Func<int, int> pick)
    {
        if (town.CoupleDayPlusOne == day + 1) return null;
        town.CoupleDayPlusOne = day + 1;
        foreach (var npc in town.Npcs)
            if (npc.PartnerId != "" && PartnerOf(town, npc) == null) npc.PartnerId = "";

        var ready = town.Npcs.Where(Ready).ToList();
        if (ready.Count < 2 || roll() >= chance) return null;
        var a = ready[pick(ready.Count)];
        var others = ready.Where(o => o != a && !Related(a, o)).ToList();
        if (others.Count == 0) return null;
        var b = others[pick(others.Count)];
        a.PartnerId = b.Id;
        b.PartnerId = a.Id;
        a.PairedDay = b.PairedDay = day;
        if (pick(2) == 0) b.Family = a.Family;
        else a.Family = b.Family;
        return (a, b);
    }
}
