using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Simulation;

/// <summary>Raids, captives and storms for sleeping towns, as short rolls (docs/DANGER.md).</summary>
public static class TownDanger
{
    /// <summary>Full-time guards: one from eight adults, then one more for every six.</summary>
    public static IEnumerable<SimPerson> Guards(SimTown t, SimConfig c)
    {
        var adults = t.People.Where(p => t.IsAdult(p, c)).OrderByDescending(p => p.Id).ToList();
        bool keen = c.Leaders && t.Leader?.Style == LeaderType.Defender;
        int from = keen ? c.GuardsFrom - 2 : c.GuardsFrom;
        return adults.Take(adults.Count < from ? 0 : 1 + (adults.Count - from) / (keen ? 4 : 6));
    }

    public static double Defence(SimTown t, SimConfig c)
    {
        int guards = Guards(t, c).Count(), able = t.People.Count(p => t.IsAdult(p, c) && p.Short < c.VerySlowAt);
        return (guards * 1.6 + Math.Max(0, able - guards) * 0.5) * 1.25;        // home ground
    }

    /// <summary>1 is average: about 300 person-days of food in store.</summary>
    public static double Wealth(SimTown t, SimConfig c) => Math.Clamp(TownPlanner.FoodStock(t, c) / c.NeedPerDay / 300, 0.3, 2.5);

    /// <summary>2 for a camp next door, 1 at 1,500 blocks, fading to nothing at 4,000.</summary>
    public static double Nearness(double distance) => distance < 0 ? 0 : distance < 1500 ? 2 - distance / 1500 : Math.Max(0, (4000 - distance) / 2500);

    public static void RunDay(SimTown t, SimConfig c)
    {
        if (t.CampDistance < 0 && t.CampStrength == 0) { t.CampDistance = t.Rng.Chance(0.7) ? t.Rng.Range(600, 4500) : -1; t.CampStrength = 3; t.CampFood = 45; }
        bool camp = t.CampDistance >= 0, hungry = camp && Camp(t, c);

        foreach (var (who, until) in t.Captives.Where(x => x.until <= t.Day).ToList())
        {
            t.Captives.RemoveAll(x => x.who == who);
            double ransom = 20 * c.NeedPerDay;
            if (who.DiesOn > t.Day && TownPlanner.FoodDays(t, c) > 8 && t.People.Count < c.MaxPeople)
            {
                double paid = t.Goods.Take(Good.Grain, ransom); paid += t.Goods.Take(Good.Veg, ransom - paid);
                if (paid >= ransom * 0.9) { t.People.Add(who); t.Returned++; TownPlanner.ReviewJobs(t, c, true); t.Note("bought a captive back"); }
            }
        }

        // A hungry camp goes for whichever town is in reach; the farther this one is, the likelier it's another
        if (c.HungryCamps && hungry && t.Day - t.LastRaidDay >= c.CampRaidGap && t.Day > c.DaysPerYear / 4 && t.Rng.Chance(0.25 * Nearness(t.CampDistance) / 2)) { if (!Ambush(t, c)) { t.HungryRaids++; Raid(t, c); } }
        else if (t.Day - t.LastRaidDay > 30 && t.Rng.Chance(c.RaidsPerYear / c.DaysPerYear * Wealth(t, c) * Nearness(t.CampDistance))) { if (!Ambush(t, c)) Raid(t, c); }
        if (t.NextStorm == 0) t.NextStorm = t.Day + (int)c.StormGapDays;
        if (t.Day >= t.NextStorm)
        {
            t.NextStorm = t.Day + (int)t.Rng.Range(c.StormGapDays * 0.6, c.StormGapDays * 1.4);
            double force = t.Rng.Range(0.3, 1) * Math.Clamp(1.2 - Defence(t, c) / 20, 0.4, 1.2);
            if (c.Character && t.Cultish) force = 0;                             // spared, at a price
            t.Repairs += force * 8;                                              // doors, thatch, fences
            if (force > 0) Hurt(t, c, force * 0.01);
        }
    }

    /// <summary>A camp prefers an easy caravan on a route it knows to a defended town (DECIDED 116). False if there's none worth it.</summary>
    private static bool Ambush(SimTown t, SimConfig c)
    {
        var cv = t.Exposed;
        if (!c.Ambushes || cv == null || cv.Arrives < t.Day || cv.Robbed) return false;
        double party = Math.Max(2, t.CampStrength * t.Rng.Range(0.4, 0.7)), guard = cv.Crew.Count * 0.6 + cv.Guards * 1.4;
        if (guard > party * 1.2) return false;                                  // too well guarded
        t.LastRaidDay = t.Day; cv.From.TripsLost++; cv.Robbed = true;
        double taken = Math.Min(cv.Food, party * c.CarryPerRaider * c.NeedPerDay);
        cv.Food -= taken; t.CampFood += taken / c.NeedPerDay;
        t.CampFood += Math.Min(cv.Wares, party * c.CarryPerRaider) * 0.5;       // sold or traded away
        foreach (var p in cv.Crew.Where(p => cv.From.People.Contains(p)).ToList())
            if (t.Rng.Chance(0.15) && t.Rng.Chance(c.DownedDies)) { cv.From.DangerDeaths++; cv.From.RaidDeaths++; TownSimulation.Remove(cv.From, c, p, "died on the road"); }
        return true;
    }

    /// <summary>The camp's own day: foraging, eating, growing or shrinking. Returns true when food is low.</summary>
    private static bool Camp(SimTown t, SimConfig c)
    {
        double s = t.CampStrength;
        t.CampFood = Math.Min(s * c.CampStoreDays, t.CampFood + s * c.CampForage * TownPlanner.Season(t, c)) - s;
        if (t.CampFood > s * 8) t.CampStrength = Math.Min(14, s + 5.0 / c.DaysPerYear);
        if (t.CampFood <= 0) { t.CampFood = 0; t.CampStrength = Math.Max(2, s * 0.985); }        // people drift away
        return t.CampFood < s * c.CampHungryAt;
    }

    private static void Raid(SimTown t, SimConfig c)
    {
        t.LastRaidDay = t.Day; t.RaidsSeen++; t.RaidsBySeason[t.Day % c.DaysPerYear * 4 / c.DaysPerYear]++;
        double party = Math.Max(2, t.CampStrength * t.Rng.Range(0.4, 0.7)), hold = Defence(t, c) / (Defence(t, c) + party);
        int able = t.People.Count(p => t.IsAdult(p, c) && p.Short < c.VerySlowAt);
        bool brutal = t.Rng.Chance(party > able ? c.BrutalWhenOutnumbered : c.BrutalChance);
        if (brutal) { t.BrutalRaids++; t.Note($"a brutal raid ({party:0} against {able})"); }
        bool beaten = hold > t.Rng.Range(0.35, 0.65);
        double loss = beaten ? 0.03 : 0.3 * (1 - hold);
        double stock = t.Goods[Good.Grain] + t.Goods[Good.Veg], carry = party * c.CarryPerRaider * c.NeedPerDay;
        loss = Math.Min(loss, carry / Math.Max(1, stock));
        foreach (var g in new[] { Good.Grain, Good.Veg }) t.CampFood += t.Goods.Take(g, t.Goods[g] * loss) / c.NeedPerDay;
        t.Goods.Take(Good.Tools, t.Goods[Good.Tools] * loss);
        t.Repairs += beaten ? 2 : 8;
        // Out for people: more go down, and those who are down aren't left alone
        if (brutal) Hurt(t, c with { DownedDies = Math.Min(1, c.DownedDies * 1.7) }, 0.45 * (1 - hold)); else Hurt(t, c, 0.18 * (1 - hold));
        if (t.People.Count(p => t.IsAdult(p, c)) <= 1) t.FellToRaid++;
        if (beaten) { t.RaidsBeaten++; t.CampStrength = Math.Max(2, t.CampStrength - party * 0.4); return; }
        var adults = t.People.Where(p => t.IsAdult(p, c)).ToList();
        int most = brutal ? 3 : 1, keep = brutal ? 2 : 3;
        for (int i = 0; i < most && adults.Count > keep && t.Rng.Chance(brutal ? 0.6 : 0.35); i++)
        {
            var p = adults[(int)(t.Rng.Value() * adults.Count)];
            adults.Remove(p);
            t.Taken++; TownSimulation.Remove(t, c, p, "taken by raiders"); p.Partner = -1;
            t.Captives.Add((p, t.Day + 15));
        }
    }

    /// <summary>Each adult may go down; most are saved, some aren't reached in time.</summary>
    internal static void Hurt(SimTown t, SimConfig c, double chance)
    {
        foreach (var p in t.People.Where(p => t.IsAdult(p, c)).ToList())
            if (t.Rng.Chance(chance) && t.Rng.Chance(c.DownedDies)) { t.DangerDeaths++; t.RaidDeaths++; TownSimulation.Remove(t, c, p, "died of wounds"); }
    }
}
